namespace ScratchGround.Kit;

/// <summary>What a notice is about, which sets its icon, colour and how long it stays.</summary>
public enum KitNoticeKind
{
    /// <summary>Something happened: saved, opened, sent.</summary>
    Info,

    /// <summary>Something worked that the person was waiting for.</summary>
    Success,

    /// <summary>Something failed. It stays twice as long and is drawn in the danger colours.</summary>
    Error,
}

/// <summary>Where notices float.</summary>
public enum KitNoticePlacement
{
    /// <summary>The top right corner, under the app's top bar.</summary>
    TopRight,

    /// <summary>The bottom right corner, above any on-screen keyboard.</summary>
    BottomRight,
}

/// <summary>A notice showing now.</summary>
/// <param name="Id">Its number, unique among the notices of one <see cref="KitNotices"/>.</param>
/// <param name="Text">What it says.</param>
/// <param name="Kind">What it is about.</param>
public readonly record struct KitNotice(int Id, string Text, KitNoticeKind Kind);

/// <summary>
/// Notices that float in a corner, go by themselves after a few seconds and never move the layout: the results of
/// work that isn't part of what the person is doing, such as a save or a download.
/// </summary>
/// <remarks>
/// <para>
/// Call <see cref="Notify"/> to post one, <see cref="Advance"/> from the scene's animation hook (keep frames coming
/// while <see cref="NeedsFrames"/> is true), <see cref="TryHandle"/> with each action the scene receives, and
/// <see cref="Describe"/> last in the scene, so the notices draw over everything.
/// </para>
/// <para>
/// A notice shows for <see cref="Seconds"/> (an error for <see cref="ErrorSeconds"/>), fading in and out over
/// <see cref="FadeSeconds"/>. At most <see cref="MaxNotices"/> show; the oldest goes first. Posting the same text
/// again restarts it instead of stacking a copy. A tap dismisses one. The notices let the pointer through to what is
/// under them except on a notice itself.
/// </para>
/// </remarks>
public sealed class KitNotices
{
    /// <summary>How long a notice shows, in seconds.</summary>
    public const double Seconds = 4.0;

    /// <summary>How long an error shows, in seconds.</summary>
    public const double ErrorSeconds = 8.0;

    /// <summary>How long a notice takes to fade in or out, in seconds.</summary>
    public const double FadeSeconds = 0.3;

    /// <summary>The most notices that show at once.</summary>
    public const int MaxNotices = 3;

    /// <summary>The start of the action a notice sends when tapped; its <see cref="KitNotice.Id"/> follows.</summary>
    public const string DismissAction = "kit-notice-dismiss:";

    private readonly List<Entry> entries = [];
    private int nextId;
    private double now;

    /// <summary>Where the notices float.</summary>
    public KitNoticePlacement Placement { get; set; } = KitNoticePlacement.TopRight;

    /// <summary>Paint aspects added to every notice, such as an app's own aspect that names it in a status bar.</summary>
    public IReadOnlyList<IElementPaintAspect> NoticeAspects { get; set; } = [];

    /// <summary>The notices showing now, oldest first.</summary>
    public IReadOnlyList<KitNotice> Showing => entries.Select(entry => entry.Notice).ToArray();

    /// <summary>True while any notice shows, so the host should keep drawing frames to fade and remove them.</summary>
    public bool NeedsFrames => entries.Count > 0;

    /// <summary>Posts a notice; blank text posts nothing.</summary>
    /// <returns>True when a notice was posted, so the scene should describe again.</returns>
    public bool Notify(string text, KitNoticeKind kind = KitNoticeKind.Info)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        entries.RemoveAll(entry => entry.Notice.Text == text);
        entries.Add(new Entry(new KitNotice(nextId++, text, kind)));
        while (entries.Count > MaxNotices)
        {
            entries.RemoveAt(0);
        }

        return true;
    }

    /// <summary>Moves the notices' clocks to <paramref name="time"/> and removes the ones whose time is up. A
    /// notice's clock starts at the first call after it was posted, so a quiet spell before then doesn't count.</summary>
    /// <param name="time">Seconds on the host's clock.</param>
    /// <returns>True when one was removed.</returns>
    public bool Advance(double time)
    {
        now = time;
        bool removed = false;
        for (int index = entries.Count - 1; index >= 0; index--)
        {
            Entry entry = entries[index];
            if (double.IsNaN(entry.ShownAt))
            {
                entry.ShownAt = time;
            }
            else if (time - entry.ShownAt >= Lifetime(entry.Notice.Kind))
            {
                entries.RemoveAt(index);
                removed = true;
            }
        }

        return removed;
    }

    /// <summary>Dismisses the notice an action names; returns true when the action was a notice's, whether or not
    /// that notice still showed.</summary>
    public bool TryHandle(string? action)
    {
        if (action is null || !action.StartsWith(DismissAction, StringComparison.Ordinal))
        {
            return false;
        }

        if (int.TryParse(action.AsSpan(DismissAction.Length), out int id))
        {
            entries.RemoveAll(entry => entry.Notice.Id == id);
        }

        return true;
    }

    /// <summary>Removes every notice.</summary>
    public void Clear() => entries.Clear();

    /// <summary>How opaque a notice is now, from 0 to 1, as it fades in and out.</summary>
    public float Opacity(int id)
    {
        foreach (Entry entry in entries)
        {
            if (entry.Notice.Id == id)
            {
                if (double.IsNaN(entry.ShownAt))
                {
                    return 1f;
                }

                double age = now - entry.ShownAt;
                double left = Lifetime(entry.Notice.Kind) - age;
                return (float)Math.Clamp(Math.Min(age, left) / FadeSeconds, 0.0, 1.0);
            }
        }

        return 0f;
    }

    /// <summary>Describes the notices floating in their corner; nothing when none show.</summary>
    /// <param name="ui">The builder to describe into, last in the scene.</param>
    /// <param name="theme">The theme to draw them in.</param>
    /// <param name="viewWidth">The window or canvas width, in DIPs.</param>
    /// <param name="inset">How far from the top (or bottom) edge, in DIPs: under the app's top bar, or above the
    /// on-screen keyboard.</param>
    public void Describe(UiBuilder ui, KitTheme theme, float viewWidth, float inset = 12)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        if (entries.Count == 0)
        {
            return;
        }

        float width = MathF.Min(340f, MathF.Max(160f, viewWidth - 24f));
        bool bottom = Placement == KitNoticePlacement.BottomRight;
        ElementAnchor corner = bottom ? ElementAnchor.RightBottom : ElementAnchor.RightTop;
        using (ui.OpenElement("kit-notices", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
                   {
                       Width = ElementSize.Fixed(width),
                       Height = ElementSize.Fit,
                   },
                   Floating = new ElementFloating(FloatingAttach.Root, corner, corner, OffsetX: -12f,
                       OffsetY: bottom ? -inset : inset, ZIndex: 90, CapturesPointer: false),
               }))
        {
            foreach (Entry entry in entries)
            {
                KitNotice notice = entry.Notice;
                float alpha = Opacity(notice.Id);
                bool error = notice.Kind == KitNoticeKind.Error;
                DrawColor fill = error ? theme.Danger : theme.Card;
                DrawColor edge = error ? theme.DangerBorder : theme.ControlBorder;
                DrawColor ink = error ? theme.OnDanger : theme.Foreground;
                (KitIconShape icon, DrawColor iconColor) = notice.Kind switch
                {
                    KitNoticeKind.Error => (KitIcons.Error, theme.OnDanger),
                    KitNoticeKind.Success => (KitIcons.Check, theme.Success),
                    _ => (KitIcons.Info, theme.Muted),
                };

                using (ui.OpenElement("notice-" + notice.Id, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Gap: 10)
                           {
                               Sides = new ElementPadding(12, 10, 12, 10),
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fit,
                           },
                           Background = new ElementBackground(fill with { A = fill.A * alpha }, theme.Radius),
                           Border = new ElementBorder(edge with { A = edge.A * alpha }, 1, theme.Radius),
                           Interaction = new ElementInteraction(DismissAction + notice.Id, theme.Radius),
                           PaintAspects = NoticeAspects,
                       }))
                {
                    KitText.Icon(ui, "icon", icon, iconColor with { A = iconColor.A * alpha });
                    KitText.Paragraph(ui, "text", notice.Text, theme.Type.Body, ink with { A = ink.A * alpha });
                }
            }
        }
    }

    private static double Lifetime(KitNoticeKind kind) => kind == KitNoticeKind.Error ? ErrorSeconds : Seconds;

    private sealed class Entry(KitNotice notice)
    {
        public KitNotice Notice { get; } = notice;

        public double ShownAt { get; set; } = double.NaN;
    }
}
