using ScratchGround.Style;

namespace ScratchGround.Tests.Style;

public sealed class ShapeDistanceTests
{
    [Theory]
    [InlineData(0, 0, -10)]    // centre: nearest edge is the top or bottom, 10 away
    [InlineData(20, 0, 0)]     // on the right edge
    [InlineData(25, 0, 5)]     // 5 past the right edge
    [InlineData(0, -13, 3)]    // 3 above the top edge
    [InlineData(23, 14, 5)]    // past the corner by (3, 4)
    [InlineData(18, 0, -2)]    // 2 inside the right edge
    public void BoxDistancesAreExact(float x, float y, float expected) =>
        Assert.Equal(expected, ShapeDistance.Box(x, y, 20, 10), 4);

    [Fact]
    public void RoundedBoxCornersAreArcs()
    {
        // The arc's centre is (16, 6) for radius 4; the box's own corner (20, 10) is sqrt(32) - 4 outside it.
        Assert.Equal(MathF.Sqrt(32) - 4, ShapeDistance.RoundedBox(20, 10, 20, 10, 4), 4);
        Assert.Equal(0, ShapeDistance.RoundedBox(16 + 4 * MathF.Cos(0.6f), 6 + 4 * MathF.Sin(0.6f), 20, 10, 4), 4);
        Assert.Equal(0, ShapeDistance.RoundedBox(20, 0, 20, 10, 4), 4);  // straight parts are unchanged
        Assert.Equal(-10, ShapeDistance.RoundedBox(0, 0, 20, 10, 4), 4);
    }

    [Fact]
    public void PillAndCircleAreRound()
    {
        Assert.Equal(0, ShapeDistance.Pill(10 + 10 * MathF.Cos(1f), 10 * MathF.Sin(1f), 20, 10), 4);
        Assert.Equal(-10, ShapeDistance.Pill(0, 0, 20, 10), 4);
        Assert.Equal(2, ShapeDistance.Circle(3, 4, 3), 4);
        Assert.Equal(-3, ShapeDistance.Circle(0, 0, 3), 4);
    }

    [Fact]
    public void ChamferedBoxMatchesItsPolygon()
    {
        const float hw = 30, hh = 14, c = 6;
        DrawPoint[] polygon =
        [
            new(-hw + c, -hh), new(hw - c, -hh), new(hw, -hh + c), new(hw, hh - c),
            new(hw - c, hh), new(-hw + c, hh), new(-hw, hh - c), new(-hw, -hh + c),
        ];
        AssertMatchesPolygon(polygon, (x, y) => ShapeDistance.ChamferedBox(x, y, hw, hh, c));
    }

    [Fact]
    public void SlantedBoxMatchesItsPolygon()
    {
        const float hw = 26, hh = 12, skew = 7; // top edge moved right by 7, bottom left by 7
        DrawPoint[] polygon = [new(-hw + skew, -hh), new(hw + skew, -hh), new(hw - skew, hh), new(-hw - skew, hh)];
        AssertMatchesPolygon(polygon, (x, y) => ShapeDistance.SlantedBox(x, y, hw, hh, skew));
        DrawPoint[] mirrored = [new(-hw - skew, -hh), new(hw - skew, -hh), new(hw + skew, hh), new(-hw + skew, hh)];
        AssertMatchesPolygon(mirrored, (x, y) => ShapeDistance.SlantedBox(x, y, hw, hh, -skew));
    }

    [Fact]
    public void DiamondMatchesItsPolygon()
    {
        DrawPoint[] polygon = [new(0, -15), new(22, 0), new(0, 15), new(-22, 0)];
        AssertMatchesPolygon(polygon, (x, y) => ShapeDistance.Diamond(x, y, 22, 15));
    }

    [Fact]
    public void ShapesFillTheirBox()
    {
        // Every kind touches its box's sides, so frames can be laid out from the box alone.
        foreach (StyleShapeKind kind in Enum.GetValues<StyleShapeKind>())
        {
            var shape = new StyleShape(kind, Radius: 2, Chamfer: 5, SlantDegrees: 20);
            var field = new ShapeField(shape, 10, 10, 60, 30);
            float leftmost = float.MaxValue, rightmost = float.MinValue, top = float.MaxValue, bottom = float.MinValue;
            for (float y = 0; y <= 50; y += 0.25f)
            {
                for (float x = 0; x <= 80; x += 0.25f)
                {
                    if (field.Distance(x, y) <= 0)
                    {
                        leftmost = MathF.Min(leftmost, x);
                        rightmost = MathF.Max(rightmost, x);
                        top = MathF.Min(top, y);
                        bottom = MathF.Max(bottom, y);
                    }
                }
            }

            float expectedLeft = kind == StyleShapeKind.Circle ? 25 : 10;
            float expectedRight = kind == StyleShapeKind.Circle ? 55 : 70;
            Assert.InRange(leftmost, expectedLeft - 0.3f, expectedLeft + 0.3f);
            Assert.InRange(rightmost, expectedRight - 0.3f, expectedRight + 0.3f);
            Assert.InRange(top, 9.7f, 10.3f);
            Assert.InRange(bottom, 39.7f, 40.3f);
        }
    }

    private static void AssertMatchesPolygon(DrawPoint[] polygon, Func<float, float, float> distance)
    {
        for (float y = -24; y <= 24; y += 1.37f)
        {
            for (float x = -40; x <= 40; x += 1.53f)
            {
                Assert.Equal(PolygonDistance(polygon, x, y), distance(x, y), 0.002);
            }
        }
    }

    /// <summary>Brute force: the nearest point on any edge, negative when inside (even-odd).</summary>
    private static float PolygonDistance(DrawPoint[] polygon, float x, float y)
    {
        float best = float.MaxValue;
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
        {
            DrawPoint a = polygon[j], b = polygon[i];
            float ex = b.X - a.X, ey = b.Y - a.Y;
            float t = Math.Clamp(((x - a.X) * ex + (y - a.Y) * ey) / (ex * ex + ey * ey), 0, 1);
            float dx = x - (a.X + ex * t), dy = y - (a.Y + ey * t);
            best = MathF.Min(best, MathF.Sqrt(dx * dx + dy * dy));
            if ((a.Y > y) != (b.Y > y) && x < a.X + (y - a.Y) * ex / ey)
            {
                inside = !inside;
            }
        }

        return inside ? -best : best;
    }
}
