namespace ScratchGround;

/// <summary>A coarse width band a layout can be written for: a phone held upright, a small tablet or a phone on its
/// side, and a large tablet or a desktop window. The widths each one starts at come from <see cref="UiSizeClasses"/>.</summary>
public enum UiSizeClass
{
    /// <summary>Narrower than <see cref="UiSizeClasses.MediumFrom"/>: one column, a bottom bar, stacked panes.</summary>
    Compact,

    /// <summary>From <see cref="UiSizeClasses.MediumFrom"/> up to <see cref="UiSizeClasses.ExpandedFrom"/>: room for
    /// two panes or a rail.</summary>
    Medium,

    /// <summary>From <see cref="UiSizeClasses.ExpandedFrom"/>: side rails, list and detail side by side.</summary>
    Expanded,
}

/// <summary>
/// The widths, in DIPs, at which <see cref="UiSizeClass.Medium"/> and <see cref="UiSizeClass.Expanded"/> start.
/// The app sets them; <see cref="Default"/> uses 600 and 840, the common phone and tablet breakpoints.
/// </summary>
/// <remarks>
/// Size classes are opt-in. Read one with <see cref="UiViewport.SizeClass"/>, or write a layout per class with
/// <see cref="ResponsiveScene{TState}"/>. Apps that don't want them branch on <see cref="UiBuilder.Viewport"/>
/// themselves, or not at all.
/// </remarks>
public sealed record UiSizeClasses
{
    /// <summary>Sets the widths the classes start at.</summary>
    /// <param name="MediumFrom">The width, in DIPs, from which a viewport is <see cref="UiSizeClass.Medium"/>.</param>
    /// <param name="ExpandedFrom">The width, in DIPs, from which a viewport is <see cref="UiSizeClass.Expanded"/>; at
    /// least <paramref name="MediumFrom"/>. Equal to it, there is no Medium band.</param>
    /// <exception cref="ArgumentOutOfRangeException">A width is not finite or not positive, or
    /// <paramref name="ExpandedFrom"/> is below <paramref name="MediumFrom"/>.</exception>
    public UiSizeClasses(float MediumFrom = 600, float ExpandedFrom = 840)
    {
        if (!float.IsFinite(MediumFrom) || MediumFrom <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MediumFrom), MediumFrom, "The width must be finite and positive.");
        }

        if (!float.IsFinite(ExpandedFrom) || ExpandedFrom < MediumFrom)
        {
            throw new ArgumentOutOfRangeException(nameof(ExpandedFrom), ExpandedFrom,
                "The width must be finite and at least MediumFrom.");
        }

        this.MediumFrom = MediumFrom;
        this.ExpandedFrom = ExpandedFrom;
    }

    /// <summary>600 and 840 DIPs.</summary>
    public static UiSizeClasses Default { get; } = new();

    /// <summary>The width, in DIPs, from which a viewport is <see cref="UiSizeClass.Medium"/>.</summary>
    public float MediumFrom { get; }

    /// <summary>The width, in DIPs, from which a viewport is <see cref="UiSizeClass.Expanded"/>.</summary>
    public float ExpandedFrom { get; }

    /// <summary>The class of a width in DIPs.</summary>
    /// <param name="width">The width in DIPs.</param>
    /// <returns>The size class it falls in.</returns>
    public UiSizeClass Classify(float width) =>
        width >= ExpandedFrom ? UiSizeClass.Expanded : width >= MediumFrom ? UiSizeClass.Medium : UiSizeClass.Compact;
}

/// <summary>
/// A description written as one layout per size class: <see cref="Describe"/> picks
/// <see cref="DescribeCompact"/>, <see cref="DescribeMedium"/> or <see cref="DescribeExpanded"/> from the builder's
/// viewport. Write the compact layout; Medium falls back to it and Expanded falls back to Medium, so override only the
/// classes that differ.
/// </summary>
/// <remarks>
/// Keep one instance (a field, or a static) and call <see cref="Describe"/> from the window's or canvas's
/// <c>Describe</c>, and from tests with a builder whose <see cref="UiBuilder.Viewport"/> is set. Override
/// <see cref="SizeClasses"/> to move the breakpoints, or <see cref="Classify"/> to choose in another way (by height
/// too, say). Keep ids the same across the layouts for anything with state, so editors, focus and scroll offsets carry
/// over when the class changes.
/// </remarks>
/// <typeparam name="TState">What the description reads, kept by the app.</typeparam>
public abstract class ResponsiveScene<TState>
{
    /// <summary>The widths the classes start at; <see cref="UiSizeClasses.Default"/> unless overridden.</summary>
    public virtual UiSizeClasses SizeClasses => UiSizeClasses.Default;

    /// <summary>Describes <paramref name="state"/> in the layout for the builder's viewport.</summary>
    /// <param name="ui">The builder to describe into; its <see cref="UiBuilder.Viewport"/> picks the layout.</param>
    /// <param name="state">What to show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="ui"/> is null.</exception>
    public void Describe(UiBuilder ui, TState state)
    {
        ArgumentNullException.ThrowIfNull(ui);
        switch (Classify(ui.Viewport))
        {
            case UiSizeClass.Compact:
                DescribeCompact(ui, state);
                break;
            case UiSizeClass.Medium:
                DescribeMedium(ui, state);
                break;
            default:
                DescribeExpanded(ui, state);
                break;
        }
    }

    /// <summary>The class a viewport is described in: by default <see cref="UiViewport.SizeClass"/> with
    /// <see cref="SizeClasses"/>.</summary>
    /// <param name="viewport">The builder's viewport.</param>
    /// <returns>The class to describe in.</returns>
    public virtual UiSizeClass Classify(UiViewport viewport) => viewport.SizeClass(SizeClasses);

    /// <summary>The layout for a narrow viewport. Every scene writes this one.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="state">What to show.</param>
    protected abstract void DescribeCompact(UiBuilder ui, TState state);

    /// <summary>The layout for a medium viewport; the compact one unless overridden.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="state">What to show.</param>
    protected virtual void DescribeMedium(UiBuilder ui, TState state) => DescribeCompact(ui, state);

    /// <summary>The layout for a wide viewport; the medium one unless overridden.</summary>
    /// <param name="ui">The builder to describe into.</param>
    /// <param name="state">What to show.</param>
    protected virtual void DescribeExpanded(UiBuilder ui, TState state) => DescribeMedium(ui, state);
}
