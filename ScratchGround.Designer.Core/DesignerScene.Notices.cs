using ScratchGround;
using ScratchGround.Designer.Shell;

namespace ScratchGround.Designer;

// How the Designer tells the person about work that isn't part of editing: file and network work, and its results.
// Work that blocks (opening a project from GitHub, reopening one at start) shows a loader over the whole Designer
// with what it is doing; the rest of the Designer waits until it ends. A result (opened, saved, committed, failed)
// shows as a notice at the top right that goes by itself after a few seconds, or at once when tapped. The status bar
// keeps the editing hints: zoom, selection, what a hovered button does.
internal sealed partial class DesignerScene
{
    private const double NoticeSeconds = 4.0;
    private const double ErrorNoticeSeconds = 8.0;
    private const double NoticeFadeSeconds = 0.3;
    private const int MaxNotices = 3;
    private const string NoticeDismissAction = "notice-dismiss:";
    private static readonly DrawColor Scrim = new(0.02f, 0.03f, 0.05f, 0.62f);

    private readonly List<Notice> notices = [];
    private int nextNoticeId;
    private string? busyMessage;

    // A notice's clock starts at the first frame after it is posted: the scene's time stands still between frames,
    // so a notice posted after a quiet spell would otherwise count that spell as time already shown.
    private sealed class Notice(int id, string text, bool isError)
    {
        public int Id { get; } = id;
        public string Text { get; } = text;
        public bool IsError { get; } = isError;
        public double ShownAt { get; set; } = double.NaN;
        public double Lifetime => IsError ? ErrorNoticeSeconds : NoticeSeconds;
    }

    /// <summary>True while blocking work runs: the loader is up and the Designer takes no input.</summary>
    internal bool IsBusy => busyMessage is not null;

    /// <summary>The loader's text, or null when no blocking work runs.</summary>
    internal string? BusyMessage => busyMessage;

    /// <summary>The notices showing now, oldest first.</summary>
    internal IReadOnlyList<string> NoticeTexts => notices.Select(notice => notice.Text).ToArray();

    /// <summary>Shows the loader, or changes its text, while blocking work runs.</summary>
    internal void ShowBusy(string message)
    {
        busyMessage = string.IsNullOrWhiteSpace(message) ? "Working…" : message;
        pressedButtonPath = null;
        hoveredButtonPath = null;
    }

    /// <summary>Takes the loader down.</summary>
    internal void EndBusy() => busyMessage = null;

    /// <summary>Shows a notice at the top right; an error stays up longer and is drawn in the danger colour.</summary>
    internal void Notify(string message, bool isError = false)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        // The same message again (a second save) restarts its notice rather than stacking a copy.
        notices.RemoveAll(notice => notice.Text == message);
        notices.Add(new Notice(nextNoticeId++, message, isError));
        while (notices.Count > MaxNotices)
        {
            notices.RemoveAt(0);
        }
    }

    private bool NoticesNeedFrames => notices.Count > 0 || busyMessage is not null;

    private void AdvanceNotices()
    {
        double now = lastInputTimeSeconds;
        for (int i = notices.Count - 1; i >= 0; i--)
        {
            Notice notice = notices[i];
            if (double.IsNaN(notice.ShownAt))
            {
                notice.ShownAt = now;
            }
            else if (now - notice.ShownAt >= notice.Lifetime)
            {
                notices.RemoveAt(i);
            }
        }
    }

    private bool HandleNoticeAction(string action)
    {
        if (!action.StartsWith(NoticeDismissAction, StringComparison.Ordinal))
        {
            return false;
        }

        if (int.TryParse(action[NoticeDismissAction.Length..], out int id))
        {
            notices.RemoveAll(notice => notice.Id == id);
        }

        return true;
    }

    // Both float over the whole Designer, so they go last in the shell's description.
    private void DescribeNoticesAndLoader(UiBuilder ui)
    {
        if (notices.Count > 0)
        {
            DescribeNotices(ui);
        }

        if (busyMessage is not null)
        {
            DescribeLoader(ui, busyMessage);
        }
    }

    private void DescribeNotices(UiBuilder ui)
    {
        float width = MathF.Min(340f, MathF.Max(160f, shellViewportWidth - 24f));
        // Just under the top bar, so the window's own buttons stay clear.
        float top = (IsNarrowShell ? 6f : 8f) + ControlHeight + 16f + 8f;
        using (ui.OpenElement("notices", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
            {
                Width = ElementSize.Fixed(width),
                Height = ElementSize.Fit
            },
            Floating = new ElementFloating(FloatingAttach.Root, ElementAnchor.RightTop, ElementAnchor.RightTop,
                OffsetX: -12f, OffsetY: top, ZIndex: 90, CapturesPointer: false)
        }))
        {
            foreach (Notice notice in notices)
            {
                float alpha = NoticeAlpha(notice);
                DrawColor fill = notice.IsError ? DangerSurface : ChromeSurface;
                DrawColor edge = notice.IsError ? new DrawColor(0.70f, 0.32f, 0.36f) : ControlBorder;
                using (ui.OpenElement($"notice-{notice.Id}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Column)
                    {
                        Sides = new ElementPadding(12, 10, 12, 10),
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fit
                    },
                    Background = new ElementBackground(fill with { A = alpha }, 8),
                    Border = new ElementBorder(edge with { A = alpha }, 1, 8),
                    Interaction = new ElementInteraction(NoticeDismissAction + notice.Id, 8),
                    PaintAspects = [new DesignerButtonName("Dismiss")]
                }))
                {
                    using (ui.OpenElement("notice-text", new ElementOptions
                    {
                        Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                        Text = new ElementText(notice.Text, BodyStyle, Foreground with { A = alpha }, Wrap: true)
                    })) { }
                }
            }
        }
    }

    // Fades in over the first moment and out over the last, so a notice doesn't blink on and off.
    private float NoticeAlpha(Notice notice)
    {
        if (double.IsNaN(notice.ShownAt))
        {
            return 1f;
        }

        double age = lastInputTimeSeconds - notice.ShownAt;
        double left = notice.Lifetime - age;
        double alpha = Math.Min(Math.Min(age, left) / NoticeFadeSeconds, 1.0);
        return (float)Math.Clamp(alpha, 0.0, 1.0);
    }

    private void DescribeLoader(UiBuilder ui, string message)
    {
        float width = MathF.Min(360f, MathF.Max(180f, shellViewportWidth - 48f));
        using (ui.OpenElement("loader", new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow,
                AlignX = ElementAlign.Center,
                AlignY = ElementAlign.Center
            },
            Background = new ElementBackground(Scrim, 0),
            Floating = new ElementFloating(FloatingAttach.Root, ZIndex: 100, CapturesPointer: true)
        }))
        {
            using (ui.OpenElement("loader-card", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 14)
                {
                    Width = ElementSize.Fixed(width),
                    Height = ElementSize.Fit,
                    AlignX = ElementAlign.Center
                },
                Background = new ElementBackground(PanelSurface, 10),
                Border = new ElementBorder(ControlBorder, 1, 10)
            }))
            {
                using (ui.OpenElement("loader-spin", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Fixed(28), Height = ElementSize.Fixed(28) },
                    PaintAspects = [BusySpinner]
                })) { }

                using (ui.OpenElement("loader-text", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Fit, Height = ElementSize.Fit },
                    Text = new ElementText(message, BodyStyle, Foreground, Wrap: true)
                })) { }
            }
        }
    }

    private static readonly BusySpinnerAspect BusySpinner = new();

    // Marks the loader's spinner slot; the arc is drawn after layout, turned by the scene's clock.
    private sealed record BusySpinnerAspect : IElementPaintAspect;

    private IEnumerable<DrawCommand> DrawBusySpinner(DrawRect slot)
    {
        const float stroke = 3f;
        float radius = MathF.Min(slot.Width, slot.Height) / 2f - stroke;
        float cx = slot.X + slot.Width / 2f;
        float cy = slot.Y + slot.Height / 2f;
        yield return new EllipseCommand(new DrawRect(cx - radius, cy - radius, radius * 2f, radius * 2f),
            Stroke: PanelBorder, StrokeWidth: stroke);

        // One turn every 0.9 seconds, the arc a quarter turn long.
        double turns = lastInputTimeSeconds / 0.9;
        float start = (float)((turns - Math.Floor(turns)) * Math.Tau);
        float end = start + MathF.PI / 2f;
        var figure = new PathFigure(
            new DrawPoint(cx + radius * MathF.Cos(start), cy + radius * MathF.Sin(start)),
            [new ArcToSegment(cx + radius * MathF.Cos(end), cy + radius * MathF.Sin(end), radius, radius)],
            IsClosed: false);
        yield return new PathCommand([figure], Stroke: AccentBorder, StrokeWidth: stroke);
    }
}
