// Parts of this folder are adapted from Clay (https://github.com/nicbarker/clay), (c) 2024 Nic Barker, zlib licence.
// See NOTICE.md in this folder.

using System.Runtime.CompilerServices;

namespace ScratchGround;

/// <summary>How a layout node sizes itself on one axis.</summary>
internal enum LayoutSizeKind : byte
{
    /// <summary>A set size. A set size of 0 sizes to the content, as it always has.</summary>
    Fixed,
    /// <summary>Sized to the content, never past the parent.</summary>
    Fit,
    /// <summary>Fills the space the parent has left.</summary>
    Grow,
    /// <summary>A fraction of the parent's content area.</summary>
    Percent
}

/// <summary>One axis of a node's sizing rule, with its limits already resolved.</summary>
internal struct LayoutAxisRule
{
    public LayoutSizeKind Kind;
    public float Min;
    /// <summary>The largest size; <see cref="float.MaxValue"/> when there is no limit.</summary>
    public float Max;
    /// <summary>The node may shrink below its content, down to <see cref="Min"/>; used for Fit text.</summary>
    public bool ShrinkPastContent;
    /// <summary>For <see cref="LayoutSizeKind.Percent"/>, the fraction of the parent's content area.</summary>
    public float Fraction;

    public static LayoutAxisRule Fixed(float size) => Limits(LayoutSizeKind.Fixed, size, size, false);

    public static LayoutAxisRule Fit(float min = 0, float max = 0, bool shrinkPastContent = false) =>
        Limits(LayoutSizeKind.Fit, min, max, shrinkPastContent);

    public static LayoutAxisRule Grow(float min = 0, float max = 0, bool shrinkPastContent = false) =>
        Limits(LayoutSizeKind.Grow, min, max, shrinkPastContent);

    public static LayoutAxisRule Percent(float fraction, float min = 0, float max = 0)
    {
        LayoutAxisRule rule = Limits(LayoutSizeKind.Percent, min, max, false);
        rule.Fraction = fraction;
        return rule;
    }

    /// <summary>Keeps a size within <see cref="Min"/> and <see cref="Max"/>.</summary>
    public readonly float Clamp(float size) => size < Min ? Min : size > Max ? Max : size;

    private static LayoutAxisRule Limits(LayoutSizeKind kind, float min, float max, bool shrink) => new()
    {
        Kind = kind,
        Min = min,
        // A max of 0 or less means no limit, so a Fixed size of 0 sizes to the content.
        Max = max <= 0 ? float.MaxValue : max,
        ShrinkPastContent = shrink
    };
}

/// <summary>
/// One element in the layout tree: what the description asked for, where it sits in the tree, and, after the layout
/// pass, its size and position. Index 0 of a tree is the viewport; every authored element follows in tree order, so
/// a node's descendants always have larger indices than the node itself.
/// </summary>
internal struct LayoutNode
{
    // What the description asked for.
    public string Path;
    public string? LocalId;
    public ElementOptions Options;

    public LayoutAxisRule WidthRule;
    public LayoutAxisRule HeightRule;
    public float PaddingLeft;
    public float PaddingRight;
    public float PaddingTop;
    public float PaddingBottom;
    public float Gap;
    public bool Row;
    public ElementAlign AlignX;
    public ElementAlign AlignY;
    /// <summary>Width divided by height to keep; 0 keeps none.</summary>
    public float AspectRatio;
    /// <summary>Wrapped text whose height is measured once the pass has settled its width.</summary>
    public bool WrapsText;
    public bool ClipX;
    public bool ClipY;
    /// <summary>Added to every child's position: the negated scroll offset on each clipped axis.</summary>
    public float ChildOffsetX;
    public float ChildOffsetY;

    /// <summary>Content with no element of its own, such as a label's measured text; counted like one Fixed child.</summary>
    public bool HasContent;
    public float ContentWidth;

    public bool IsFloating;
    /// <summary>The node a floating node is placed against: its parent, or the viewport (index 0).</summary>
    public int FloatTarget;
    public ElementAnchor ElementPoint;
    public ElementAnchor ParentPoint;
    public float FloatOffsetX;
    public float FloatOffsetY;
    public short ZIndex;

    // Where it sits in the tree. Layout children leave floating children out; those are separate roots.
    public int Parent;
    public int FirstChild;
    public int LastChild;
    public int NextSibling;
    public int ChildCount;
    /// <summary>Every child in tree order, floating ones included, for paint order and clip ancestors.</summary>
    public int FirstAnyChild;
    public int LastAnyChild;
    public int NextAnySibling;

    // What the pass worked out.
    public float Width;
    public float Height;
    public float MinWidth;
    public float MinHeight;
    public float X;
    public float Y;

    // What the painter works out.
    public int ArrangedIndex;
    public IReadOnlyList<string> ClipAncestors;
    /// <summary>Paths of the ancestors with a transform this node is drawn through, outermost first.</summary>
    public IReadOnlyList<string> TransformAncestors;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public readonly float Size(bool xAxis) => xAxis ? Width : Height;
}
