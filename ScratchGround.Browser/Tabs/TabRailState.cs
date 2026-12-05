using ScratchGround;

namespace ScratchGround.Browser.Tabs;

public enum TabRailMode
{
    Collapsed,
    HoverExpanded,
    PinnedExpanded
}

public sealed class TabRailState
{
    public const float CollapsedWidthDips = 44f;
    public const float ExpandedWidthDips = 240f;
    public const double DefaultHoverExitGraceSeconds = 0.20;
    public const double DefaultTransitionDurationSeconds = 0.14;

    private readonly double hoverExitGraceSeconds;
    private readonly ScalarTransition visualWidth;
    private double? pendingHoverExitDeadline;

    public TabRailState(
        double transitionDurationSeconds = DefaultTransitionDurationSeconds,
        double hoverExitGraceSeconds = DefaultHoverExitGraceSeconds)
    {
        this.hoverExitGraceSeconds = Math.Max(0, hoverExitGraceSeconds);
        visualWidth = new ScalarTransition(CollapsedWidthDips, transitionDurationSeconds, Easing.OutCubic);
    }

    public TabRailMode Mode { get; private set; } = TabRailMode.Collapsed;

    public bool IsPinned => Mode == TabRailMode.PinnedExpanded;

    /// <summary>Width reserved in resting layout. Hover-expansion never changes this, avoiding viewport reflow.</summary>
    public float LayoutWidthDips => IsPinned ? ExpandedWidthDips : CollapsedWidthDips;

    /// <summary>Current animated visual width in DIPs (used for the hover overlay).</summary>
    public float VisualWidthDips => visualWidth.Value;

    public bool IsOverlayVisible => !IsPinned && (Mode == TabRailMode.HoverExpanded || visualWidth.Value > CollapsedWidthDips + 0.5f);

    public bool IsAnimating => visualWidth.IsRunning || pendingHoverExitDeadline.HasValue;

    public bool TogglePin(double nowSeconds)
    {
        pendingHoverExitDeadline = null;
        if (Mode == TabRailMode.PinnedExpanded)
        {
            Mode = TabRailMode.Collapsed;
            visualWidth.Retarget(CollapsedWidthDips, nowSeconds);
        }
        else
        {
            Mode = TabRailMode.PinnedExpanded;
            visualWidth.Retarget(ExpandedWidthDips, nowSeconds);
        }

        return true;
    }

    public bool UpdatePointer(float dipX, float dipY, DrawRect bodyBounds, double nowSeconds)
    {
        if (bodyBounds.Width <= 0 || bodyBounds.Height <= 0)
        {
            return false;
        }

        if (Mode == TabRailMode.PinnedExpanded)
        {
            pendingHoverExitDeadline = null;
            return false;
        }

        float activeWidth = Math.Max(LayoutWidthDips, VisualWidthDips);
        bool inVerticalRange = dipY >= bodyBounds.Y && dipY <= bodyBounds.Bottom;
        bool inRailZone = inVerticalRange && dipX >= bodyBounds.X && dipX <= bodyBounds.X + activeWidth;

        if (inRailZone)
        {
            pendingHoverExitDeadline = null;
            if (Mode != TabRailMode.HoverExpanded)
            {
                Mode = TabRailMode.HoverExpanded;
                visualWidth.Retarget(ExpandedWidthDips, nowSeconds);
                return true;
            }

            if (visualWidth.Target < ExpandedWidthDips)
            {
                visualWidth.Retarget(ExpandedWidthDips, nowSeconds);
                return true;
            }

            return false;
        }

        if (Mode == TabRailMode.HoverExpanded && pendingHoverExitDeadline is null)
        {
            pendingHoverExitDeadline = nowSeconds + hoverExitGraceSeconds;
            return true;
        }

        return false;
    }

    public bool OnPointerLeftWindow(double nowSeconds)
    {
        if (Mode == TabRailMode.HoverExpanded && pendingHoverExitDeadline is null)
        {
            pendingHoverExitDeadline = nowSeconds + hoverExitGraceSeconds;
            return true;
        }

        return false;
    }

    public bool Advance(double nowSeconds)
    {
        bool changed = false;

        if (pendingHoverExitDeadline is { } deadline && nowSeconds >= deadline)
        {
            pendingHoverExitDeadline = null;
            if (Mode == TabRailMode.HoverExpanded)
            {
                Mode = TabRailMode.Collapsed;
                visualWidth.Retarget(CollapsedWidthDips, nowSeconds);
                changed = true;
            }
        }

        if (visualWidth.Advance(nowSeconds))
        {
            changed = true;
        }

        return changed;
    }

    public bool ContainsOverlayPoint(float dipX, float dipY, DrawRect bodyBounds)
    {
        if (!IsOverlayVisible || bodyBounds.Width <= 0 || bodyBounds.Height <= 0)
        {
            return false;
        }

        return dipX >= bodyBounds.X &&
               dipX <= bodyBounds.X + VisualWidthDips &&
               dipY >= bodyBounds.Y &&
               dipY <= bodyBounds.Bottom;
    }

    public float ComputeViewportWidth(float totalBodyWidthDips)
    {
        return Math.Max(0f, totalBodyWidthDips - LayoutWidthDips);
    }
}
