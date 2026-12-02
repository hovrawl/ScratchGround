using ScratchGround;

namespace ScratchGround.Tests;

public class BorderGeometryTests
{
    [Fact]
    public void Create_PreservesSignedFractionalDipsAndInsetsEveryEdge()
    {
        DrawRect bounds = new(-10.75f, -4.5f, 30.5f, 20.25f);
        BorderGeometry geometry = BorderGeometry.Create(bounds, 6.5f, 1.25f)!.Value;

        Assert.Equal(bounds, geometry.OuterBounds);
        Assert.Equal(6.5f, geometry.OuterRadius);
        Assert.Equal(new DrawRect(-9.5f, -3.25f, 28, 17.75f), geometry.InnerBounds);
        Assert.Equal(5.25f, geometry.InnerRadius);
        DrawRect inner = geometry.InnerBounds!.Value;
        Assert.Equal(1.25f, inner.X - bounds.X);
        Assert.Equal(1.25f, inner.Y - bounds.Y);
        Assert.Equal(1.25f, bounds.Right - inner.Right);
        Assert.Equal(1.25f, bounds.Bottom - inner.Bottom);
    }

    [Theory]
    [InlineData(100, 20)]
    [InlineData(20, 100)]
    public void Create_ClampsOuterAndInnerRadii(float width, float height)
    {
        BorderGeometry geometry = BorderGeometry.Create(new(0, 0, width, height), 100, 2)!.Value;

        Assert.Equal(10, geometry.OuterRadius);
        Assert.Equal(8, geometry.InnerRadius);
        DrawRect inner = geometry.InnerBounds!.Value;
        Assert.True(geometry.InnerRadius <= MathF.Min(inner.Width, inner.Height) / 2);
    }

    [Theory]
    [InlineData(0, 3, 0)]
    [InlineData(2, 3, 0)]
    [InlineData(3, 3, 0)]
    [InlineData(5, 3, 2)]
    public void Create_HandlesSquareCornersAndWidthAtOrBeyondRadius(float radius, float width, float innerRadius)
    {
        BorderGeometry geometry = BorderGeometry.Create(new(0, 0, 40, 20), radius, width)!.Value;

        Assert.Equal(radius, geometry.OuterRadius);
        Assert.Equal(new DrawRect(3, 3, 34, 14), geometry.InnerBounds);
        Assert.Equal(innerRadius, geometry.InnerRadius);
    }

    [Theory]
    [InlineData(20, 10, 0)]
    [InlineData(0, 10, 1)]
    [InlineData(20, 0, 1)]
    [InlineData(-20, 10, 1)]
    [InlineData(20, -10, 1)]
    public void Create_ReturnsNullForZeroWidthOrNonpositiveDimensions(float width, float height, float borderWidth)
    {
        Assert.Null(BorderGeometry.Create(new(-5, 2, width, height), 4, borderWidth));
    }

    [Theory]
    [InlineData(40, 20, 10)]
    [InlineData(20, 40, 10)]
    [InlineData(40, 20, 11)]
    [InlineData(40, 20, float.MaxValue)]
    public void Create_FillsWholeOuterWhenBorderConsumesInterior(float width, float height, float borderWidth)
    {
        DrawRect bounds = new(-2.5f, 4.25f, width, height);
        BorderGeometry geometry = BorderGeometry.Create(bounds, 100, borderWidth)!.Value;

        Assert.Equal(bounds, geometry.OuterBounds);
        Assert.Equal(10, geometry.OuterRadius);
        Assert.Null(geometry.InnerBounds);
        Assert.Equal(0, geometry.InnerRadius);
    }

    [Fact]
    public void Create_ThinBorderRetainsAHoleAndConcentricRoundedCorners()
    {
        BorderGeometry geometry = BorderGeometry.Create(new(-20, 10, 100, 60), 12, 4)!.Value;
        DrawRect outer = geometry.OuterBounds;
        DrawRect inner = geometry.InnerBounds!.Value;

        Assert.Equal(outer.X + outer.Width / 2, inner.X + inner.Width / 2);
        Assert.Equal(outer.Y + outer.Height / 2, inner.Y + inner.Height / 2);
        Assert.Equal(outer.X + geometry.OuterRadius, inner.X + geometry.InnerRadius);
        Assert.Equal(outer.Y + geometry.OuterRadius, inner.Y + geometry.InnerRadius);
        Assert.Equal(outer.Right - geometry.OuterRadius, inner.Right - geometry.InnerRadius);
        Assert.Equal(outer.Bottom - geometry.OuterRadius, inner.Bottom - geometry.InnerRadius);
        Assert.True(inner.Width > 0 && inner.Height > 0);
    }

    [Fact]
    public void Create_SquareRingAreaExcludesTheCenter()
    {
        BorderGeometry geometry = BorderGeometry.Create(new(0, 0, 40, 20), 0, 3)!.Value;
        DrawRect inner = geometry.InnerBounds!.Value;

        float ringArea = geometry.OuterBounds.Width * geometry.OuterBounds.Height - inner.Width * inner.Height;
        Assert.Equal(324, ringArea);
        Assert.Equal(new DrawRect(3, 3, 34, 14), inner);
    }

    public static TheoryData<DrawRect> InvalidBounds => new()
    {
        new(float.NaN, 0, 20, 10),
        new(0, float.NaN, 20, 10),
        new(0, 0, float.NaN, 10),
        new(0, 0, 20, float.NaN),
        new(float.PositiveInfinity, 0, 20, 10),
        new(0, float.NegativeInfinity, 20, 10),
        new(0, 0, float.PositiveInfinity, 10),
        new(0, 0, 20, float.NegativeInfinity),
        new(float.MaxValue, 0, float.MaxValue, 10),
        new(0, float.MaxValue, 20, float.MaxValue),
        new(float.MinValue, 0, float.MinValue, 10),
        new(0, float.MinValue, 20, float.MinValue)
    };

    [Theory]
    [MemberData(nameof(InvalidBounds))]
    public void Create_RejectsNonfiniteBoundsAndOverflowingEdgesEvenForZeroWidth(DrawRect bounds)
    {
        Assert.Throws<ArgumentOutOfRangeException>("bounds", () => BorderGeometry.Create(bounds, 0, 0));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-0.25f)]
    public void Create_RejectsInvalidRadiusEvenForEmptyBounds(float radius)
    {
        Assert.Throws<ArgumentOutOfRangeException>("radius", () => BorderGeometry.Create(new(0, 0, 0, 0), radius, 0));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-0.25f)]
    public void Create_RejectsInvalidWidthEvenForEmptyBounds(float width)
    {
        Assert.Throws<ArgumentOutOfRangeException>("width", () => BorderGeometry.Create(new(0, 0, 0, 0), 0, width));
    }
}
