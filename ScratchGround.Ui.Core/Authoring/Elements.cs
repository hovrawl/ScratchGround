namespace ScratchGround;

/// <summary>The direction an element lays out its children in.</summary>
public enum ElementDirection
{
    /// <summary>Children are stacked top to bottom. This is the default.</summary>
    Column,

    /// <summary>Children are placed left to right.</summary>
    Row
}

/// <summary>How an element's width or height is decided. See <see cref="ElementSize"/>.</summary>
public enum ElementSizeMode
{
    /// <summary>
    /// The size wraps the content: children plus gaps and padding, or the measured text for a text element. A Fit
    /// text width can shrink below the text when the parent is short of room; the text then ends in an ellipsis or
    /// wraps.
    /// </summary>
    Fit,

    /// <summary>
    /// The size takes the room the parent has left: along the parent's direction, Grow siblings share the space
    /// that is not used by the other children; across it, the element fills the parent's content area.
    /// </summary>
    Grow,

    /// <summary>The size is exactly <see cref="ElementSize.Value"/> logical units (DIPs).</summary>
    Fixed,

    /// <summary>
    /// The size is a fraction (<see cref="ElementSize.Value"/>, 0 to 1) of the parent's content area: the parent's
    /// size less its padding and, along the parent's direction, the gaps between its children.
    /// </summary>
    Percent
}

/// <summary>
/// The width or height an element asks for: <see cref="Fit"/> to its content, <see cref="Grow"/> into the space
/// its parent has left, <see cref="Fixed(float)"/> to an exact size in logical units (DIPs), or
/// <see cref="Percent(float)"/> of the parent's content area.
/// </summary>
/// <remarks>
/// <para>Fit, Grow and Percent sizes take limits with <c>with</c>:
/// <c>ElementSize.Grow with { Min = 120, Max = 480 }</c> grows to fill the room but never below 120 or above 480.
/// <see cref="Shrink"/> lets the element go below its content, down to <see cref="Min"/>, when the parent is short
/// of room; the content keeps its size and overflows, so clip or ellipsize it.</para>
/// <para>A Fixed size, <see cref="Min"/> and <see cref="Max"/> must be finite numbers of 0 or more, a
/// <see cref="Max"/> other than 0 must not be below <see cref="Min"/>, and a Percent must be from 0 to 1 (rules
/// SGUI007 and SGUI012); otherwise <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/>
/// throws <see cref="ArgumentOutOfRangeException"/>.</para>
/// </remarks>
/// <param name="Mode">How the size is decided.</param>
/// <param name="Value">
/// The size in logical units (DIPs) when <paramref name="Mode"/> is <see cref="ElementSizeMode.Fixed"/>, or the
/// fraction of the parent's content area (0 to 1) when it is <see cref="ElementSizeMode.Percent"/>; ignored otherwise.
/// </param>
public readonly record struct ElementSize(ElementSizeMode Mode, float Value = 0)
{
    /// <summary>Wraps the content: children plus gaps and padding, or the measured text. This is the default.</summary>
    public static ElementSize Fit => new(ElementSizeMode.Fit);

    /// <summary>Takes the room the parent has left on this axis, shared with Grow siblings.</summary>
    public static ElementSize Grow => new(ElementSizeMode.Grow);

    /// <summary>An exact size in logical units (DIPs).</summary>
    /// <param name="value">The size; must be finite and 0 or more (rule SGUI007), or layout throws.</param>
    /// <returns>A Fixed size of <paramref name="value"/>.</returns>
    public static ElementSize Fixed(float value) => new(ElementSizeMode.Fixed, value);

    /// <summary>A fraction of the parent's content area on this axis.</summary>
    /// <param name="fraction">From 0 to 1, so 0.5 is half (rule SGUI012), or layout throws.</param>
    /// <returns>A Percent size of <paramref name="fraction"/>.</returns>
    public static ElementSize Percent(float fraction) => new(ElementSizeMode.Percent, fraction);

    /// <summary>
    /// The smallest size in logical units (DIPs) for a Fit, Grow or Percent size; 0, the default, sets none. Ignored
    /// for a Fixed size.
    /// </summary>
    public float Min { get; init; }

    /// <summary>
    /// The largest size in logical units (DIPs) for a Fit, Grow or Percent size; 0, the default, sets none. Ignored
    /// for a Fixed size.
    /// </summary>
    public float Max { get; init; }

    /// <summary>
    /// Lets a Fit or Grow size go below its content, down to <see cref="Min"/>, when the parent is short of room. The
    /// content keeps its size and overflows. Fit text already does this; ignored for Fixed and Percent sizes.
    /// </summary>
    public bool Shrink { get; init; }
}

/// <summary>Where children sit on an axis when they don't fill it. See <see cref="ElementLayout.AlignX"/>.</summary>
public enum ElementAlign : byte
{
    /// <summary>At the left or top. This is the default.</summary>
    Start,

    /// <summary>In the middle.</summary>
    Center,

    /// <summary>At the right or bottom.</summary>
    End
}

/// <summary>
/// Padding with its own value for each side, in whole logical units (DIPs). Set it as <see cref="ElementLayout.Sides"/>.
/// </summary>
/// <remarks>Each side must be a whole number from 0 to 65535 (rule SGUI005), like <see cref="ElementLayout.Padding"/>.</remarks>
/// <param name="Left">Space inside the left edge.</param>
/// <param name="Top">Space inside the top edge.</param>
/// <param name="Right">Space inside the right edge.</param>
/// <param name="Bottom">Space inside the bottom edge.</param>
public readonly record struct ElementPadding(float Left = 0, float Top = 0, float Right = 0, float Bottom = 0)
{
    /// <summary>The same padding on all four sides.</summary>
    /// <param name="value">The padding.</param>
    /// <returns>Padding of <paramref name="value"/> on every side.</returns>
    public static ElementPadding All(float value) => new(value, value, value, value);

    /// <summary>One padding for the left and right, another for the top and bottom.</summary>
    /// <param name="horizontal">The left and right padding.</param>
    /// <param name="vertical">The top and bottom padding.</param>
    /// <returns>The padding.</returns>
    public static ElementPadding Symmetric(float horizontal, float vertical) =>
        new(horizontal, vertical, horizontal, vertical);
}

/// <summary>
/// How an element lays out its children and sizes itself, in logical units (DIPs). These are requests; the
/// resulting geometry is in the <see cref="ElementFrame"/> that layout returns.
/// </summary>
/// <remarks>
/// <paramref name="Padding"/> and <paramref name="Gap"/> must be whole numbers from 0 to 65535 (rule SGUI005).
/// Layout does not round them: a fraction or a negative value makes
/// <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> throw
/// <see cref="ArgumentOutOfRangeException"/>, so compute them with whole numbers or round them yourself.
/// </remarks>
/// <param name="Direction">The direction children are laid out in.</param>
/// <param name="Padding">Space inside each of the four edges, in whole logical units (DIPs).</param>
/// <param name="Gap">Space between neighbouring children, in whole logical units (DIPs).</param>
public readonly record struct ElementLayout(
    ElementDirection Direction = ElementDirection.Column,
    float Padding = 0,
    float Gap = 0)
{
    /// <summary>The requested width. Defaults to <see cref="ElementSize.Fit"/>.</summary>
    public ElementSize Width { get; init; } = ElementSize.Fit;

    /// <summary>The requested height. Defaults to <see cref="ElementSize.Fit"/>.</summary>
    public ElementSize Height { get; init; } = ElementSize.Fit;

    /// <summary>
    /// Where the children sit across the element when they don't fill its width: in a row, the whole run of
    /// children moves; in a column, each child is placed on its own. <see cref="ElementAlign.Start"/> by default.
    /// </summary>
    /// <remarks>This places children, not the text of a label; a floating child is placed by its own anchors.</remarks>
    public ElementAlign AlignX { get; init; }

    /// <summary>
    /// Where the children sit down the element when they don't fill its height: in a column, the whole run of
    /// children moves; in a row, each child is placed on its own. <see cref="ElementAlign.Start"/> by default.
    /// </summary>
    public ElementAlign AlignY { get; init; }

    /// <summary>
    /// Padding with its own value for each side. When set, it replaces <see cref="Padding"/> on every side; null, the
    /// default, uses <see cref="Padding"/> all round.
    /// </summary>
    public ElementPadding? Sides { get; init; }

    /// <summary>
    /// Keeps the element's width divided by its height at this ratio, so 2 is twice as wide as it is tall: the width
    /// is settled first and the height follows it. 0, the default, keeps no ratio. Must be finite and 0 or more
    /// (rule SGUI012).
    /// </summary>
    public float AspectRatio { get; init; }

    /// <summary>The padding on each side as layout uses it: <see cref="Sides"/> when set, otherwise <see cref="Padding"/> all round.</summary>
    public ElementPadding EffectivePadding => Sides ?? ElementPadding.All(Padding);
}

/// <summary>
/// A solid fill behind the element's content, optionally with rounded corners. Paint-only: it does not affect
/// layout.
/// </summary>
/// <remarks>
/// The radius also rounds the area where <see cref="ElementOptions.Cursor"/> applies (when the element has no
/// <see cref="ElementInteraction"/>) and where a floating element blocks the pointer. Use a finite radius of 0 or
/// more; layout does not check it.
/// </remarks>
/// <param name="Color">The fill colour (used when <see cref="Brush"/> is null).</param>
/// <param name="Radius">The corner radius in logical units (DIPs), used when <see cref="Corners"/> is null.</param>
public readonly record struct ElementBackground(DrawColor Color, float Radius = 0)
{
    /// <summary>Optional explicit brush (solid or linear gradient). When set, overrides <see cref="Color"/>.</summary>
    public DrawBrush? Brush { get; init; }

    /// <summary>Optional independent corner radii. When set, overrides <see cref="Radius"/>.</summary>
    public CornerRadii? Corners { get; init; }

    /// <summary>The effective corner radii.</summary>
    public CornerRadii EffectiveCorners => Corners ?? CornerRadii.All(Radius);

    /// <summary>Creates a gradient or explicit-brush background with a uniform corner radius.</summary>
    public static ElementBackground FromBrush(DrawBrush brush, float radius = 0) =>
        new(brush.StartColor, radius) { Brush = brush };

    /// <summary>Creates a gradient or explicit-brush background with per-corner radii.</summary>
    public static ElementBackground FromBrush(DrawBrush brush, CornerRadii corners) =>
        new(brush.StartColor, corners.Max) { Brush = brush, Corners = corners };
}

/// <summary>
/// A uniform or gradient-stroked border drawn inside the element's bounds, over its children. Paint-only: it does not
/// reserve layout space (add padding for that) or change hit-testing.
/// </summary>
/// <remarks>
/// <paramref name="Width"/> and <paramref name="Radius"/> must be finite and 0 or more (rule SGUI007); otherwise
/// <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> throws
/// <see cref="ArgumentOutOfRangeException"/>. A width of 0 draws nothing. The border is not cut by the element's
/// own <see cref="ElementOptions.Clip"/>.
/// </remarks>
/// <param name="Color">The border colour (used when <see cref="Brush"/> is null).</param>
/// <param name="Width">The border thickness in logical units (DIPs).</param>
/// <param name="Radius">The outer corner radius in logical units (DIPs), used when <see cref="Corners"/> is null.</param>
public readonly record struct ElementBorder(DrawColor Color, float Width = 1, float Radius = 0)
{
    /// <summary>Optional explicit brush (solid or linear gradient, such as a top-edge specular highlight fading down).</summary>
    public DrawBrush? Brush { get; init; }

    /// <summary>Optional independent corner radii. When set, overrides <see cref="Radius"/>.</summary>
    public CornerRadii? Corners { get; init; }

    /// <summary>The effective outer corner radii.</summary>
    public CornerRadii EffectiveCorners => Corners ?? CornerRadii.All(Radius);

    /// <summary>Creates an explicit-brush border with a uniform corner radius.</summary>
    public static ElementBorder FromBrush(DrawBrush brush, float width = 1, float radius = 0) =>
        new(brush.StartColor, width, radius) { Brush = brush };

    /// <summary>Creates an explicit-brush border with per-corner radii.</summary>
    public static ElementBorder FromBrush(DrawBrush brush, float width, CornerRadii corners) =>
        new(brush.StartColor, width, corners.Max) { Brush = brush, Corners = corners };
}

/// <summary>A soft elevation shadow painted behind an element's bounds. Paint-only: it does not affect layout.</summary>
/// <param name="OffsetX">Horizontal shadow offset in logical units (DIPs).</param>
/// <param name="OffsetY">Vertical shadow offset in logical units (DIPs).</param>
/// <param name="BlurRadius">Softness blur radius in logical units (DIPs).</param>
/// <param name="Color">Shadow colour and opacity.</param>
/// <param name="Spread">Expands or contracts the shadow caster in DIPs before blurring.</param>
/// <param name="Corners">Optional shadow corner radii; defaults to the element's background corners when null.</param>
public readonly record struct ElementShadow(
    float OffsetX,
    float OffsetY,
    float BlurRadius,
    DrawColor Color,
    float Spread = 0,
    CornerRadii? Corners = null);

/// <summary>
/// Text drawn in the element's bounds. <paramref name="Runs"/> style ranges of it (colour, weight, italic,
/// underline, strikethrough, background); runs that change layout are measured too. Text with runs is not
/// drawn from the bitmap glyph cache.
/// </summary>
/// <remarks>
/// <para>An element with text must be a leaf: give it no children (rule SGUI002), or layout throws
/// <see cref="NotSupportedException"/>. To put text in a styled box, nest a text element inside a container.</para>
/// <para>Without <paramref name="Wrap"/> the text is one line and ends in an ellipsis when it is cut short. With
/// it, a Fit or Grow width needs every ancestor to be a <see cref="ElementDirection.Column"/> with a Fixed or Grow
/// width (rule SGUI001), and a Fixed width must be larger than twice the padding (rule SGUI005); otherwise layout
/// throws. Wrapped text also needs an <see cref="ITextLayoutMeasurer"/> (the host's measurer is one).</para>
/// <para><paramref name="Style"/> needs a font family, a size above 0 and a weight from 1 to 999 (rule SGUI007).</para>
/// </remarks>
/// <param name="Content">The text to draw.</param>
/// <param name="Style">Font family, size in logical units (DIPs) and weight.</param>
/// <param name="Color">The text colour.</param>
/// <param name="Wrap">Wraps the text over lines at the element's width instead of drawing one line.</param>
/// <param name="CacheBitmap">
/// Draws the text from the renderer's GPU glyph cache, which is faster for short labels drawn every frame.
/// Ignored when <paramref name="Runs"/> is set.
/// </param>
/// <param name="Runs">Optional styled ranges of <paramref name="Content"/>.</param>
public readonly record struct ElementText(
    string Content,
    TextStyle Style,
    DrawColor Color,
    bool Wrap = false,
    bool CacheBitmap = false,
    TextRuns? Runs = null);

/// <summary>Paint-only image stretched to the element bounds; does not supply an intrinsic layout size.</summary>
/// <remarks>Give the element a Fixed or Grow size: the image has no size of its own, so Fit gives it only its padding.</remarks>
/// <param name="Image">The image to draw.</param>
public readonly record struct ElementImage(PixelImage Image);

/// <summary>Paint-only zero-copy GPU shared texture stretched to the element bounds; does not supply an intrinsic layout size.</summary>
/// <remarks>When an element has both this and an <see cref="ElementImage"/>, only the shared texture is drawn.</remarks>
/// <param name="Texture">The texture frame to draw.</param>
public readonly record struct ElementSharedTexture(SharedTextureFrame Texture);

/// <summary>Strongly-typed interaction command pairing an action name with an optional typed payload.</summary>
/// <param name="Name">The action name the application matches on. Must not be empty or white space when used on an element.</param>
/// <param name="Payload">Optional data for the action, such as the item it applies to.</param>
public readonly record struct UiAction(string Name, object? Payload = null)
{
    /// <summary>Returns the same action with a different payload.</summary>
    /// <param name="payload">The new payload.</param>
    /// <returns>A copy of this action carrying <paramref name="payload"/>.</returns>
    public UiAction With(object? payload) => new(Name, payload);

    /// <summary>Makes an action from a command object: its type name is the action name and the object is the payload.</summary>
    /// <typeparam name="TCommand">The command type; its simple name becomes <see cref="Name"/>.</typeparam>
    /// <param name="command">The command, kept as <see cref="Payload"/>.</param>
    /// <returns>The action for <paramref name="command"/>.</returns>
    public static UiAction For<TCommand>(TCommand command) where TCommand : notnull =>
        new(typeof(TCommand).Name, command);

    /// <summary>Makes an action with no payload from its name.</summary>
    /// <param name="name">The action name.</param>
    public static implicit operator UiAction(string name) => new(name);
}

/// <summary>A point of a box, for placing a floating element against what it is attached to.</summary>
public enum ElementAnchor
{
    /// <summary>The top-left corner.</summary>
    LeftTop,

    /// <summary>The middle of the left edge.</summary>
    LeftCenter,

    /// <summary>The bottom-left corner.</summary>
    LeftBottom,

    /// <summary>The middle of the top edge.</summary>
    CenterTop,

    /// <summary>The centre of the box.</summary>
    CenterCenter,

    /// <summary>The middle of the bottom edge.</summary>
    CenterBottom,

    /// <summary>The top-right corner.</summary>
    RightTop,

    /// <summary>The middle of the right edge.</summary>
    RightCenter,

    /// <summary>The bottom-right corner.</summary>
    RightBottom
}

/// <summary>What a floating element is placed against.</summary>
public enum FloatingAttach
{
    /// <summary>The element's parent in the description.</summary>
    Parent,

    /// <summary>The whole layout viewport.</summary>
    Root
}

/// <summary>
/// Clips an element's content to its bounds along either axis: along a clipped axis the element can be laid out smaller
/// than its children need (they keep their sizes and are cut off where they pass its edge), so content that can't shrink
/// (text) never pushes the element's own parents past their room. Children cut off this way are not hit-tested there.
/// </summary>
/// <remarks>
/// The offsets must be finite (rule SGUI007); otherwise
/// <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> throws
/// <see cref="ArgumentOutOfRangeException"/>. Floating descendants are not cut by this clip.
/// </remarks>
/// <param name="Horizontal">Whether content is cut at the left and right edges.</param>
/// <param name="Vertical">Whether content is cut at the top and bottom edges.</param>
/// <param name="OffsetX">
/// How far the children are scrolled left, in logical units: they are laid out <c>OffsetX</c> further left than they
/// would be. Ignored unless <paramref name="Horizontal"/> is clipped. The application owns the value and its range
/// (see <see cref="ScrollArea"/> or <see cref="ScrollModel"/>).
/// </param>
/// <param name="OffsetY">How far the children are scrolled up; ignored unless <paramref name="Vertical"/> is clipped.</param>
public readonly record struct ElementClip(bool Horizontal = true, bool Vertical = true, float OffsetX = 0, float OffsetY = 0)
{
    /// <summary>Clips both axes at zero scroll offset.</summary>
    public ElementClip() : this(Horizontal: true, Vertical: true, OffsetX: 0, OffsetY: 0)
    {
    }

    /// <summary>
    /// Marks the horizontal axis as one the app scrolls. It changes no layout or drawing: it tells
    /// <see cref="ElementFrame.FindOverflow"/> that content past the left or right edge is meant to be reached by
    /// scrolling, so it isn't reported. A clip that doesn't scroll is assumed not to be meant to overflow.
    /// </summary>
    public bool ScrollsX { get; init; }

    /// <summary>
    /// Marks the vertical axis as one the app scrolls. <see cref="ScrollArea.Clip"/> sets it. Like
    /// <see cref="ScrollsX"/>, it changes no layout or drawing.
    /// </summary>
    public bool ScrollsY { get; init; }

    /// <summary>Optional uniform corner radius for rounded clipping, in logical units (DIPs).</summary>
    public float Radius { get; init; }

    /// <summary>Optional independent corner radii for rounded clipping. Overrides <see cref="Radius"/> when set.</summary>
    public CornerRadii? Corners { get; init; }

    /// <summary>The effective clip corner radii.</summary>
    public CornerRadii EffectiveCorners => Corners ?? CornerRadii.All(Radius);
}

/// <summary>
/// Lifts an element (and its subtree) out of its parent's flow: it takes no space there, is placed with its
/// <see cref="ElementPoint"/> on the attached box's <see cref="ParentPoint"/> plus the offset, and is painted and
/// hit-tested after the rest of the frame, higher <see cref="ZIndex"/> later. Its own size follows its layout; Grow
/// sizes to the attached box. While <see cref="CapturesPointer"/>, a point inside it never reaches what lies beneath.
/// </summary>
/// <remarks>
/// The offsets must be finite (rule SGUI007); otherwise
/// <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/> throws
/// <see cref="ArgumentOutOfRangeException"/>. Enum values outside their defined members make it throw
/// <see cref="ArgumentException"/>. A floating element is not cut by its ancestors' clips.
/// </remarks>
/// <param name="AttachTo">What the element is placed against.</param>
/// <param name="ElementPoint">The point of this element that is placed.</param>
/// <param name="ParentPoint">The point of the attached box it is placed on.</param>
/// <param name="OffsetX">Added to the placed position, in logical units (DIPs); positive moves right.</param>
/// <param name="OffsetY">Added to the placed position, in logical units (DIPs); positive moves down.</param>
/// <param name="ZIndex">Paint and hit-test order among floating elements; higher is on top. Ties keep description order.</param>
/// <param name="CapturesPointer">Whether the element hides what lies beneath it from hit-testing and cursor resolution.</param>
public readonly record struct ElementFloating(
    FloatingAttach AttachTo = FloatingAttach.Parent,
    ElementAnchor ElementPoint = ElementAnchor.LeftTop,
    ElementAnchor ParentPoint = ElementAnchor.LeftTop,
    float OffsetX = 0,
    float OffsetY = 0,
    short ZIndex = 0,
    bool CapturesPointer = true)
{
    /// <summary>Floats attached to the parent's top-left corner while capturing pointer input.</summary>
    public ElementFloating()
        : this(FloatingAttach.Parent, ElementAnchor.LeftTop, ElementAnchor.LeftTop, 0, 0, 0, CapturesPointer: true)
    {
    }
}

/// <summary>Opt in to pointer targeting; application code owns the action and its state.</summary>
/// <remarks>
/// <para>The element must have a named id and <paramref name="Action"/> must not be empty or white space
/// (rule SGUI003); otherwise <see cref="UiLayout.Arrange(IReadOnlyList{ElementDescription}, float, float)"/>
/// throws <see cref="ArgumentException"/>. <paramref name="Radius"/> must be finite and 0 or more (rule SGUI007), or it
/// throws <see cref="ArgumentOutOfRangeException"/>.</para>
/// <para>This only makes the element a target for <see cref="ElementFrame.HitTest"/>; what a press, hover or
/// focus means is up to the application.</para>
/// </remarks>
/// <param name="Action">The action name the application matches on when this element is hit.</param>
/// <param name="Radius">Corner radius of the hit area in logical units (DIPs); usually the background's radius.</param>
/// <param name="Payload">Optional data for the action, such as the item this element shows.</param>
public readonly record struct ElementInteraction(string Action, float Radius = 0, object? Payload = null)
{
    /// <summary>Makes an interaction from a <see cref="UiAction"/>, taking its name and payload.</summary>
    /// <param name="action">The action; its name must not be empty or white space (rule SGUI003).</param>
    /// <param name="radius">Corner radius of the hit area in logical units (DIPs); finite and 0 or more.</param>
    public ElementInteraction(UiAction action, float radius = 0)
        : this(action.Name, radius, action.Payload)
    {
    }

    /// <summary>Structured view of the action name and optional payload for tuple/type pattern matching.</summary>
    public UiAction Command => new(Action, Payload);
}

/// <summary>
/// Marker for application-owned, paint-only element data. Implementations should be immutable;
/// the default renderer ignores aspects it does not explicitly handle.
/// </summary>
/// <remarks>
/// Draw your aspects by passing a subclass of <see cref="ElementAspectRenderer"/> to the host (the host options'
/// <c>AspectRenderer</c>) or to a <see cref="UiLayout"/> you make yourself, and reading
/// <see cref="ElementOptions.PaintAspects"/> there.
/// </remarks>
public interface IElementPaintAspect
{
}

/// <summary>Platform-neutral semantic cursor shape for an element or host override.</summary>
public enum UiCursor
{
    /// <summary>The normal arrow.</summary>
    Default,

    /// <summary>A pointing hand, for links and buttons.</summary>
    Pointer,

    /// <summary>The text I-beam.</summary>
    Text,

    /// <summary>A crosshair, for precise picking.</summary>
    Crosshair,

    /// <summary>Four arrows, for moving something.</summary>
    Move,

    /// <summary>The "not allowed" sign.</summary>
    NotAllowed,

    /// <summary>The busy cursor; the application is not taking input.</summary>
    Wait,

    /// <summary>The arrow with a busy indicator; the application still takes input.</summary>
    Progress,

    /// <summary>The arrow with a question mark.</summary>
    Help,

    /// <summary>A left-right resize arrow.</summary>
    ResizeHorizontal,

    /// <summary>An up-down resize arrow.</summary>
    ResizeVertical,

    /// <summary>A diagonal resize arrow from top-left to bottom-right.</summary>
    ResizeNwSe,

    /// <summary>A diagonal resize arrow from top-right to bottom-left.</summary>
    ResizeNeSw,

    /// <summary>No cursor is shown.</summary>
    None
}

/// <summary>
/// The optional aspects of one element: layout, paint, text, interaction, cursor, floating, clipping and transform. Plain data
/// with no native resources, behaviour or widget type.
/// </summary>
/// <remarks>
/// Every aspect is optional and they combine freely, with two limits checked by layout: an element with
/// <see cref="Text"/> can't have children (rule SGUI002), and one with <see cref="Interaction"/> needs a named id
/// (rule SGUI003). Background, border, image, shared texture, editable text, transform and paint aspects are paint-only: they
/// never change the element's size.
/// </remarks>
public sealed record ElementOptions
{
    internal static readonly ElementOptions Default = new();

    private IReadOnlyList<IElementPaintAspect> paintAspects = Array.Empty<IElementPaintAspect>();

    /// <summary>Direction, padding, gap and size requests. Defaults to a Fit-sized column with no padding or gap.</summary>
    public ElementLayout Layout { get; init; }

    /// <summary>A fill behind the content. Paint-only.</summary>
    public ElementBackground? Background { get; init; }

    /// <summary>A soft elevation drop shadow painted behind the background. Paint-only.</summary>
    public ElementShadow? Shadow { get; init; }

    /// <summary>A border drawn inside the bounds, over the children. Paint-only.</summary>
    public ElementBorder? Border { get; init; }

    /// <summary>An image stretched to the bounds. Paint-only; give the element a Fixed or Grow size.</summary>
    public ElementImage? Image { get; init; }

    /// <summary>A GPU shared texture stretched to the bounds. Paint-only; drawn instead of <see cref="Image"/> when both are set.</summary>
    public ElementSharedTexture? SharedTexture { get; init; }

    /// <summary>Text drawn in the bounds; a Fit size follows its measured size. The element must be a leaf (rule SGUI002).</summary>
    public ElementText? Text { get; init; }

    /// <summary>
    /// An editable field to draw, from <see cref="TextEditor.Snapshot"/>. Paint-only: it does not size the element,
    /// so give the element a Fixed or Grow size. Drawn instead of <see cref="Text"/> when both are set.
    /// </summary>
    public TextEditorSnapshot? EditableText { get; init; }

    /// <summary>Makes the element a hit-test target. Needs a named id and a non-empty action (rule SGUI003).</summary>
    public ElementInteraction? Interaction { get; init; }

    /// <summary>
    /// The cursor shown over the element. Null leaves the cursor to whatever lies beneath; the topmost element under
    /// the pointer with a cursor set wins.
    /// </summary>
    public UiCursor? Cursor { get; init; }

    /// <summary>Places the element over the layout rather than in its parent's flow (an overlay, a popup).</summary>
    public ElementFloating? Floating { get; init; }

    /// <summary>Cuts the element's content off at its bounds, letting it be smaller than that content needs.</summary>
    public ElementClip? Clip { get; init; }

    /// <summary>What the element is and what to call it, for tests, assistants and later screen readers. Null for what its
    /// text and interaction already say.</summary>
    public ElementSemantics? Semantics { get; init; }

    /// <summary>
    /// Rotates, skews, scales or moves the element and its subtree when drawn, around an origin in its bounds, like a
    /// CSS transform. Paint-only: layout and neighbours are unchanged, and hit-testing follows what is drawn.
    /// </summary>
    public ElementTransform? Transform { get; init; }

    /// <summary>Application-defined paint data, copied when assigned and ignored by default.</summary>
    /// <exception cref="ArgumentNullException">The assigned list is null.</exception>
    /// <exception cref="ArgumentException">The assigned list contains a null item.</exception>
    public IReadOnlyList<IElementPaintAspect> PaintAspects
    {
        get => paintAspects;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Count == 0)
            {
                paintAspects = Array.Empty<IElementPaintAspect>();
                return;
            }

            IElementPaintAspect[] snapshot = new IElementPaintAspect[value.Count];
            for (int index = 0; index < snapshot.Length; index++)
            {
                IElementPaintAspect aspect = value[index];
                if (aspect is null)
                {
                    throw new ArgumentException("Paint aspects cannot contain null values.", nameof(value));
                }

                snapshot[index] = aspect;
            }

            paintAspects = Array.AsReadOnly(snapshot);
        }
    }
}

/// <summary>
/// One element of a description: its id, options and children. Descriptions are rebuilt every pass, so keep state
/// such as hover, focus or scroll position in the application, keyed by named ids.
/// </summary>
/// <param name="Id">The element's id, unique among its siblings, or null for an anonymous layout node.</param>
/// <param name="Options">What the element shows and how it lays out.</param>
/// <param name="Children">The child elements, in layout and paint order.</param>
public sealed record ElementDescription(
    string? Id,
    ElementOptions Options,
    IReadOnlyList<ElementDescription> Children);

/// <summary>
/// One description pass on the owning UI thread. Named IDs are local to their parent;
/// null IDs are anonymous layout nodes and must not be used for persistent state.
/// Call <see cref="Reset"/> to reuse one builder instance across frames without reallocating internal storage.
/// </summary>
/// <remarks>
/// Make a new builder for each pass, open elements with <see cref="OpenElement"/> inside <c>using</c> blocks so
/// they nest, then call <see cref="Complete"/> and hand the result to layout (or return it from
/// <c>WindowsUiWindow.Describe</c>). The builder checks ids and nesting; the rules on element options are checked
/// when the description is laid out, and the build analyzer reports most of them as SGUI001 to SGUI007 warnings.
/// </remarks>
/// <example>
/// A column with a text label and a button, then the finished description:
/// <code>
/// var ui = new UiBuilder();
/// TextStyle body = new("Segoe UI", 14);
/// DrawColor ink = new(0.92f, 0.94f, 0.97f);
/// using (ui.OpenElement("panel", new ElementOptions
///        {
///            Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 8) { Width = ElementSize.Grow },
///            Background = new ElementBackground(new DrawColor(0.10f, 0.11f, 0.14f), Radius: 8)
///        }))
/// {
///     using (ui.OpenElement("title", new ElementOptions { Text = new ElementText("Settings", body, ink) }))
///     {
///     }
///
///     // Interactive: a named id and an action. Only interactive elements are hit, so clicks on the label reach "save".
///     using (ui.OpenElement("save", new ElementOptions
///            {
///                Layout = new ElementLayout(Padding: 8),
///                Background = new ElementBackground(new DrawColor(0.25f, 0.50f, 0.90f), Radius: 6),
///                Interaction = new ElementInteraction("save", Radius: 6),
///                Cursor = UiCursor.Pointer
///            }))
///     {
///         using (ui.OpenElement("label", new ElementOptions { Text = new ElementText("Save", body, ink) }))
///         {
///         }
///     }
/// }
///
/// IReadOnlyList&lt;ElementDescription&gt; roots = ui.Complete();
/// </code>
/// </example>
public sealed class UiBuilder
{
    private readonly List<NodeEntry> nodes = [];
    private readonly Stack<int> parents = new();
    private int firstRoot = -1;
    private int lastRoot = -1;
    private int rootCount;
    private int passGeneration;
    private bool completed;
    private bool hostLocked;
    private bool inHostPass;
    private UiViewport viewport;
    private UiAppearance appearance;

    /// <summary>
    /// The size this description is laid out at, in DIPs. Hosts set it before each <c>Describe</c>, so a description
    /// can switch layouts at a size; see <see cref="UiViewport"/>.
    /// </summary>
    /// <remarks>
    /// <c>default</c> (<see cref="UiViewport.IsKnown"/> false) on a new builder. On a builder you create yourself, in a
    /// test or a tool, set it before describing; <see cref="Reset"/> keeps it. A host-owned builder's viewport can only
    /// be read.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Set on a host-owned builder.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Set to a negative or non-finite width, height or scale.</exception>
    public UiViewport Viewport
    {
        get => viewport;
        set
        {
            ThrowIfHostLocked();
            if (inHostPass)
            {
                throw new InvalidOperationException("The host sets the viewport of the UiBuilder it passes to Describe.");
            }

            UiViewport.Validate(value, nameof(value));
            viewport = value;
        }
    }

    /// <summary>
    /// Whether the user's system asks for light or dark colours. Hosts set it before each <c>Describe</c> and describe
    /// again when it changes, so a description can follow the system; see <see cref="UiAppearance"/>.
    /// </summary>
    /// <remarks>
    /// <c>default</c> (<see cref="UiAppearance.IsKnown"/> false) on a new builder. On a builder you create yourself, in a
    /// test or a tool, set it before describing; <see cref="Reset"/> keeps it. A host-owned builder's appearance can only
    /// be read.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Set on a host-owned builder.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Set to a colour scheme that isn't defined.</exception>
    public UiAppearance Appearance
    {
        get => appearance;
        set
        {
            ThrowIfHostLocked();
            if (inHostPass)
            {
                throw new InvalidOperationException("The host sets the appearance of the UiBuilder it passes to Describe.");
            }

            UiAppearance.Validate(value, nameof(value));
            appearance = value;
        }
    }

    /// <summary>
    /// Opens an element as a child of the innermost open element (or as a root), and returns the scope that closes it.
    /// Elements opened before the scope is disposed become its children.
    /// </summary>
    /// <remarks>
    /// Always dispose the scope, with a <c>using</c> statement or declaration (rule SGUI006): an unclosed scope makes
    /// <see cref="Complete"/> throw, and scopes closed out of order throw <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <param name="id">
    /// The element's id, unique among its siblings (rule SGUI004), or null for an anonymous layout node. Use a named
    /// id for anything interactive or anything you look up later with <see cref="ElementAddress"/>.
    /// </param>
    /// <param name="options">What the element shows and how it lays out; null for an empty Fit-sized column.</param>
    /// <returns>The scope to dispose when the element's children are done.</returns>
    /// <exception cref="InvalidOperationException"><see cref="Complete"/> has already been called on this builder, or a host-owned builder was used outside <c>Describe</c>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is empty or white space, or a sibling already has the same id (rule SGUI004).
    /// </exception>
    public ElementScope OpenElement(string? id = null, ElementOptions? options = null)
    {
        ThrowIfHostLocked();
        if (completed)
        {
            throw new InvalidOperationException("Start a new UiBuilder for each description pass.");
        }

        if (id is not null && string.IsNullOrWhiteSpace(id))
        {
            throw new ArgumentException("Use a non-empty local ID, or null for an anonymous element.", nameof(id));
        }

        int parentIndex = parents.TryPeek(out int currentParent) ? currentParent : -1;
        if (id is not null)
        {
            int siblingIndex = parentIndex >= 0 ? nodes[parentIndex].FirstChild : firstRoot;
            while (siblingIndex >= 0)
            {
                NodeEntry sibling = nodes[siblingIndex];
                if (string.Equals(sibling.Id, id, StringComparison.Ordinal))
                {
                    throw new ArgumentException($"Duplicate sibling element ID '{id}'.", nameof(id));
                }

                siblingIndex = sibling.NextSibling;
            }
        }

        int nodeIndex = nodes.Count;
        nodes.Add(new NodeEntry(id, options ?? ElementOptions.Default));
        if (parentIndex >= 0)
        {
            NodeEntry parent = nodes[parentIndex];
            if (parent.FirstChild < 0)
            {
                parent.FirstChild = nodeIndex;
            }
            else
            {
                NodeEntry previousLast = nodes[parent.LastChild];
                previousLast.NextSibling = nodeIndex;
                nodes[parent.LastChild] = previousLast;
            }

            parent.LastChild = nodeIndex;
            parent.ChildCount++;
            nodes[parentIndex] = parent;
        }
        else
        {
            if (firstRoot < 0)
            {
                firstRoot = nodeIndex;
            }
            else
            {
                NodeEntry previousLast = nodes[lastRoot];
                previousLast.NextSibling = nodeIndex;
                nodes[lastRoot] = previousLast;
            }

            lastRoot = nodeIndex;
            rootCount++;
        }

        parents.Push(nodeIndex);
        return new ElementScope(this, nodeIndex, passGeneration);
    }

    /// <summary>Finish after all scopes close. Returned children cannot be mutated through the builder.</summary>
    /// <returns>The root elements, in the order they were opened.</returns>
    /// <exception cref="InvalidOperationException">
    /// An element scope is still open (rule SGUI006), or this builder has already completed.
    /// </exception>
    public IReadOnlyList<ElementDescription> Complete()
    {
        ThrowIfHostLocked();
        if (inHostPass)
        {
            throw new InvalidOperationException(
                "Do not call Complete() on the host-owned UiBuilder inside Describe.");
        }

        ValidateReadyToComplete();
        IReadOnlyList<ElementDescription> result = SnapshotRange(firstRoot, rootCount);
        completed = true;
        return result;
    }

    /// <summary>Clears authored nodes and starts a fresh description pass while reusing internal buffers.</summary>
    public void Reset()
    {
        ThrowIfHostLocked();
        if (inHostPass)
        {
            throw new InvalidOperationException(
                "Do not call Reset() on the host-owned UiBuilder inside Describe.");
        }

        ResetInternal();
    }

    internal void BeginHostPass(UiViewport size, UiAppearance look = default)
    {
        UiViewport.Validate(size, nameof(size));
        UiAppearance.Validate(look, nameof(look));
        viewport = size;
        appearance = look;
        hostLocked = false;
        inHostPass = true;
        ResetInternal();
    }

    internal void EndHostPass()
    {
        inHostPass = false;
        ResetInternal();
        hostLocked = true;
    }

    internal void TrimExcess()
    {
        if (nodes.Count == 0 && nodes.Capacity > 64)
        {
            nodes.Capacity = 64;
        }
    }

    private void ResetInternal()
    {
        nodes.Clear();
        parents.Clear();
        firstRoot = -1;
        lastRoot = -1;
        rootCount = 0;
        completed = false;
        unchecked { passGeneration++; }
    }

    private void ThrowIfHostLocked()
    {
        if (hostLocked)
        {
            throw new InvalidOperationException(
                "Do not keep or mutate the host-owned UiBuilder outside Describe.");
        }
    }

    internal ReadOnlySpan<NodeEntry> BeginDirectArrange(out int firstRootIndex, out int totalRoots)
    {
        ThrowIfHostLocked();
        ValidateReadyToComplete();
        completed = true;
        firstRootIndex = firstRoot;
        totalRoots = rootCount;
        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(nodes);
    }

    private void ValidateReadyToComplete()
    {
        if (completed)
        {
            throw new InvalidOperationException("This description pass has already completed.");
        }

        if (parents.Count != 0)
        {
            throw new InvalidOperationException("Close all element scopes before completing the description.");
        }
    }

    private void Close(int nodeIndex, int generation)
    {
        if (generation != passGeneration || nodeIndex < 0 || nodeIndex >= nodes.Count || nodes[nodeIndex].Closed)
        {
            return;
        }

        if (!parents.TryPeek(out int current) || current != nodeIndex)
        {
            throw new InvalidOperationException("Element scopes must close in reverse opening order.");
        }

        parents.Pop();
        NodeEntry entry = nodes[nodeIndex];
        entry.Closed = true;
        nodes[nodeIndex] = entry;
    }

    private IReadOnlyList<ElementDescription> SnapshotRange(int firstIndex, int count)
    {
        if (count == 0)
        {
            return Array.Empty<ElementDescription>();
        }

        var descriptions = new ElementDescription[count];
        int current = firstIndex;
        for (int index = 0; index < count; index++)
        {
            NodeEntry entry = nodes[current];
            IReadOnlyList<ElementDescription> children = entry.ChildCount == 0
                ? Array.Empty<ElementDescription>()
                : SnapshotRange(entry.FirstChild, entry.ChildCount);
            descriptions[index] = new ElementDescription(entry.Id, entry.Options, children);
            current = entry.NextSibling;
        }

        return Array.AsReadOnly(descriptions);
    }

    internal struct NodeEntry(string? id, ElementOptions options)
    {
        public readonly string? Id = id;
        public readonly ElementOptions Options = options;
        public int FirstChild = -1;
        public int LastChild = -1;
        public int NextSibling = -1;
        public int ChildCount = 0;
        public bool Closed = false;
    }

    /// <summary>
    /// Zero-allocation scope returned by <see cref="OpenElement"/>. Double-dispose on a copied scope value is a safe
    /// no-op because closed state and pass generation are tracked on the owning <see cref="UiBuilder"/>.
    /// </summary>
    public readonly struct ElementScope : IDisposable
    {
        private readonly UiBuilder? builder;
        private readonly int nodeIndex;
        private readonly int generation;

        internal ElementScope(UiBuilder builder, int nodeIndex, int generation)
        {
            this.builder = builder;
            this.nodeIndex = nodeIndex;
            this.generation = generation;
        }

        /// <summary>Closes this element scope on the owning <see cref="UiBuilder"/>.</summary>
        public void Dispose() => builder?.Close(nodeIndex, generation);
    }
}