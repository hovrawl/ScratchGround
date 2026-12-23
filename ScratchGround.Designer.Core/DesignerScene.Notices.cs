using ScratchGround;
using ScratchGround.Designer.Shell;
using ScratchGround.Kit;

namespace ScratchGround.Designer;

// How the Designer tells the person about work that isn't part of editing: file and network work, and its results.
// Work that blocks (opening a project from GitHub, reopening one at start) shows the Kit's loader over the whole
// Designer with what it is doing; the rest of the Designer waits until it ends. A result (opened, saved, committed,
// failed) shows as one of the Kit's notices at the top right, which goes by itself after a few seconds, or at once
// when tapped. The status bar keeps the editing hints: zoom, selection, what a hovered button does.
internal sealed partial class DesignerScene
{
    /// <summary>The Designer's look for the Kit's pieces: the Kit's dark theme at the Designer's compact sizes.</summary>
    internal static KitTheme KitTheme { get; } = KitThemes.Dark with { Type = KitTypeScale.Compact(), ControlHeight = MouseControlHeight };

    /// <summary>The aspect renderer the Designer's hosts use, so the Kit's icons and spinner draw.</summary>
    public static ElementAspectRenderer AspectRenderer { get; } = new KitAspectRenderer();

    private readonly KitNotices notices = new() { NoticeAspects = [new DesignerButtonName("Dismiss")] };
    private string? busyMessage;

    /// <summary>True while blocking work runs: the loader is up and the Designer takes no input.</summary>
    internal bool IsBusy => busyMessage is not null;

    /// <summary>The loader's text, or null when no blocking work runs.</summary>
    internal string? BusyMessage => busyMessage;

    /// <summary>The notices showing now, oldest first.</summary>
    internal IReadOnlyList<string> NoticeTexts => notices.Showing.Select(notice => notice.Text).ToArray();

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
    internal void Notify(string message, bool isError = false) =>
        notices.Notify(message, isError ? KitNoticeKind.Error : KitNoticeKind.Info);

    private bool NoticesNeedFrames => notices.NeedsFrames || busyMessage is not null;

    private void AdvanceNotices() => notices.Advance(lastInputTimeSeconds);

    private bool HandleNoticeAction(string action) => notices.TryHandle(action);

    // Both float over the whole Designer, so they go last in the shell's description.
    private void DescribeNoticesAndLoader(UiBuilder ui)
    {
        // Just under the top bar, so the window's own buttons stay clear.
        notices.Describe(ui, KitTheme, shellViewportWidth, (IsNarrowShell ? 6f : 8f) + ControlHeight + 16f + 8f);
        if (busyMessage is not null)
        {
            KitLoader.Describe(ui, KitTheme, busyMessage, lastInputTimeSeconds, shellViewportWidth);
        }
    }
}
