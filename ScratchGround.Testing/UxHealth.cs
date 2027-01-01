using System.Globalization;
using ScratchGround.Automation;

namespace ScratchGround.Testing;

/// <summary>One viewport size and colour scheme to audit in <see cref="UiAppUxExtensions.CheckUxHealthAsync"/>.</summary>
/// <param name="Name">Human-readable label (e.g., "Phone", "Desktop").</param>
/// <param name="Width">Viewport width in DIPs.</param>
/// <param name="Height">Viewport height in DIPs.</param>
/// <param name="ColorScheme">Optional system appearance to test at this size.</param>
public readonly record struct UiUxViewport(
    string Name,
    float Width,
    float Height,
    UiColorScheme ColorScheme = UiColorScheme.Dark);

/// <summary>What kind of UX issue <see cref="UiAppUxExtensions.CheckUxHealthAsync"/> detected.</summary>
public enum UiUxIssueKind
{
    /// <summary>Content overflows its container or viewport.</summary>
    Overflow,

    /// <summary>An interactive element on a compact viewport is smaller than the minimum touch target.</summary>
    SmallTouchTarget,

    /// <summary>An interactive element has no visible text and no semantic name.</summary>
    UnnamedInteractiveControl,

    /// <summary>Opening an overlay shifted or resized the underlying content.</summary>
    OverlayCausedReflow,
}

/// <summary>One UX health finding reported by <see cref="UiAppUxExtensions.CheckUxHealthAsync"/>.</summary>
public sealed record UiUxIssue(
    UiUxIssueKind Kind,
    string Viewport,
    string Element,
    string Message);

/// <summary>Configuration for <see cref="UiAppUxExtensions.CheckUxHealthAsync"/>.</summary>
public sealed record UiUxHealthOptions
{
    /// <summary>Default responsive audit viewports: Phone, Small Phone, Landscape Phone, Tablet, and Desktop.</summary>
    public static IReadOnlyList<UiUxViewport> DefaultViewports { get; } =
    [
        new("Phone Dark", 390, 844, UiColorScheme.Dark),
        new("Phone Light", 390, 844, UiColorScheme.Light),
        new("Small Phone", 320, 568, UiColorScheme.Dark),
        new("Phone Landscape", 844, 390, UiColorScheme.Dark),
        new("Tablet", 768, 1024, UiColorScheme.Dark),
        new("Desktop", 1280, 800, UiColorScheme.Dark),
    ];

    /// <summary>The viewports to resize through and inspect.</summary>
    public IReadOnlyList<UiUxViewport> Viewports { get; init; } = DefaultViewports;

    /// <summary>Viewport widths below this threshold are checked against <see cref="MinTouchTarget"/>.</summary>
    public float CompactWidth { get; init; } = 600;

    /// <summary>Minimum width/height in DIPs for interactive elements on compact viewports; 0 disables the check.</summary>
    public float MinTouchTarget { get; init; } = 30;

    /// <summary>Whether to flag interactive controls that have neither text nor a semantic name.</summary>
    public bool RequireInteractiveNames { get; init; } = true;
}

/// <summary>The aggregated findings from a UX health audit.</summary>
public sealed record UiUxReport(IReadOnlyList<UiUxIssue> Issues)
{
    /// <summary>True when no issues were reported.</summary>
    public bool IsHealthy => Issues.Count == 0;

    /// <summary>Formats all issues into a readable multi-line summary.</summary>
    public string Format() => Issues.Count == 0
        ? "UX health check passed with no issues."
        : string.Join('\n', Issues.Select(issue => $"[{issue.Viewport}] {issue.Kind} ({issue.Element}): {issue.Message}"));
}

/// <summary>Reusable UX health checks that run on any <see cref="UiApp"/> (headless, browser, or Windows).</summary>
public static class UiAppUxExtensions
{
    /// <summary>Resizes the app across the configured viewports and collects layout overflow, touch target and naming issues.</summary>
    public static async Task<UiUxReport> CheckUxHealthAsync(this UiApp app, UiUxHealthOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(app);
        options ??= new UiUxHealthOptions();
        var issues = new List<UiUxIssue>();

        foreach (UiUxViewport vp in options.Viewports)
        {
            await app.SetColorSchemeAsync(vp.ColorScheme);
            await app.ResizeAsync(vp.Width, vp.Height);

            IReadOnlyList<LayoutOverflow> overflows = await app.FindOverflowAsync();
            foreach (LayoutOverflow finding in overflows)
            {
                string elem = string.Join(", ", finding.Elements.Select(e => UiTree.Name(e.Path)));
                issues.Add(new UiUxIssue(UiUxIssueKind.Overflow, vp.Name, elem, UiApp.Describe(finding)));
            }

            ElementFrame frame = app.Frame;
            bool compact = vp.Width < options.CompactWidth;
            foreach (ArrangedElement element in frame.Elements)
            {
                if (element.Options.Interaction is null)
                {
                    continue;
                }

                // Ignore structural capture backdrops (scrims, dialog bodies, scroll thumbs).
                if (element.Id is "kit-popup" or "kit-sheet" or "kit-dialog" or "sheet-card" ||
                    (element.Id?.StartsWith("kit-thumb-", StringComparison.Ordinal) == true))
                {
                    continue;
                }

                DrawRect b = element.Bounds;
                if (b.Width <= 0 || b.Height <= 0)
                {
                    continue;
                }

                string label = UiTree.Name(element.Path);
                if (compact && options.MinTouchTarget > 0 &&
                    (b.Width < options.MinTouchTarget || b.Height < options.MinTouchTarget))
                {
                    issues.Add(new UiUxIssue(
                        UiUxIssueKind.SmallTouchTarget,
                        vp.Name,
                        label,
                        string.Create(CultureInfo.InvariantCulture,
                            $"Interactive control is {b.Width:0.#}x{b.Height:0.#} DIPs (minimum {options.MinTouchTarget:0.#}).")));
                }

                if (options.RequireInteractiveNames)
                {
                    ElementSemantics? sem = Semantics.Of(frame, element);
                    if (sem is { Role: UiRole.Button or UiRole.Tab or UiRole.MenuItem or UiRole.Switch or UiRole.CheckBox } &&
                        string.IsNullOrWhiteSpace(sem.Value.Name))
                    {
                        issues.Add(new UiUxIssue(
                            UiUxIssueKind.UnnamedInteractiveControl,
                            vp.Name,
                            label,
                            $"Interactive {sem.Value.Role} has no visible text and no ElementSemantics.Name."));
                    }
                }
            }
        }

        return new UiUxReport(issues);
    }

    /// <summary>Runs <see cref="CheckUxHealthAsync"/> and throws <see cref="UiTestException"/> if any issue is found.</summary>
    public static async Task AssertUxHealthAsync(this UiApp app, UiUxHealthOptions? options = null)
    {
        UiUxReport report = await app.CheckUxHealthAsync(options);
        if (!report.IsHealthy)
        {
            throw new UiTestException("UX health check failed:\n" + report.Format());
        }
    }

    /// <summary>
    /// Verifies that tapping <paramref name="trigger"/> opens a floating overlay (menu, dialog, or floating card)
    /// without shifting or resizing <paramref name="anchorContent"/>.
    /// </summary>
    public static async Task AssertOverlayDoesNotReflowAsync(
        this UiApp app,
        UiElement trigger,
        UiElement anchorContent,
        UiPointerKind pointerKind = UiPointerKind.Mouse,
        float tolerance = 0.5f)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(anchorContent);

        DrawRect before = anchorContent.Bounds;
        int floatingBefore = CountFloating(app.Frame);

        await trigger.TapAsync(pointerKind);

        DrawRect after = anchorContent.Bounds;
        int floatingAfter = CountFloating(app.Frame);

        if (floatingAfter <= floatingBefore)
        {
            throw new UiTestException("Expected tapping the trigger to open a floating overlay, but no new floating element appeared.");
        }

        bool moved = MathF.Abs(before.X - after.X) > tolerance ||
                     MathF.Abs(before.Y - after.Y) > tolerance ||
                     MathF.Abs(before.Width - after.Width) > tolerance ||
                     MathF.Abs(before.Height - after.Height) > tolerance;
        if (moved)
        {
            throw new UiTestException(string.Create(CultureInfo.InvariantCulture,
                $"Opening the overlay reflowed underlying content from ({before.X:0.#},{before.Y:0.#} {before.Width:0.#}x{before.Height:0.#}) " +
                $"to ({after.X:0.#},{after.Y:0.#} {after.Width:0.#}x{after.Height:0.#})."));
        }
    }

    private static int CountFloating(ElementFrame frame)
    {
        int count = 0;
        foreach (ArrangedElement element in frame.Elements)
        {
            if (element.Options.Floating is not null)
            {
                count++;
            }
        }

        return count;
    }
}
