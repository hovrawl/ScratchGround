namespace ScratchGround.Tests;

/// <summary>
/// The layout options added in 0.3.0: Percent sizes, Min and Max limits, Shrink, child alignment, padding per side,
/// aspect ratio, wrapped text under any ancestor, and dropping commands that can't show.
/// </summary>
public sealed class LayoutOptionsTests
{
    private static readonly DrawColor Ink = new(0.1f, 0.1f, 0.1f);

    [Fact]
    public void PercentWidthsShareTheContentAreaLessPaddingAndGaps()
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row, Padding: 10, Gap: 10)
            {
                Width = ElementSize.Fixed(400), Height = ElementSize.Fixed(100)
            },
            Box("half", new() { Width = ElementSize.Percent(0.5f), Height = ElementSize.Fixed(30) }),
            Box("quarter", new() { Width = ElementSize.Percent(0.25f), Height = ElementSize.Fixed(30) }),
            Box("fixed", new() { Width = ElementSize.Fixed(20), Height = ElementSize.Fixed(30) })));

        // 400 less 20 of padding and 20 of gaps leaves 360.
        Assert.Equal(new DrawRect(10, 10, 180, 30), Bounds(frame, "half"));
        Assert.Equal(new DrawRect(200, 10, 90, 30), Bounds(frame, "quarter"));
        Assert.Equal(new DrawRect(300, 10, 20, 30), Bounds(frame, "fixed"));
    }

    [Fact]
    public void PercentHeightIsAShareOfTheParentHeightAndKeepsItsLimits()
    {
        ElementFrame frame = Arrange(Box("column", new() { Width = ElementSize.Fixed(200), Height = ElementSize.Fixed(300) },
            Box("half", new() { Width = ElementSize.Grow, Height = ElementSize.Percent(0.5f) }),
            Box("capped", new() { Width = ElementSize.Grow, Height = ElementSize.Percent(0.5f) with { Max = 60 } })));

        Assert.Equal(new DrawRect(0, 0, 200, 150), Bounds(frame, "half"));
        Assert.Equal(new DrawRect(0, 150, 200, 60), Bounds(frame, "capped"));
    }

    [Fact]
    public void GrowStopsAtItsMaxAndLeavesTheRestToOtherGrowSiblings()
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row) { Width = ElementSize.Fixed(400), Height = ElementSize.Fixed(50) },
            Box("capped", new() { Width = ElementSize.Grow with { Max = 100 }, Height = ElementSize.Grow }),
            Box("rest", new() { Width = ElementSize.Grow, Height = ElementSize.Grow })));

        Assert.Equal(100, Bounds(frame, "capped").Width);
        Assert.Equal(300, Bounds(frame, "rest").Width);
    }

    [Fact]
    public void GrowAndFitKeepTheirMinWhenThereIsNoRoom()
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row) { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
            Box("fixed", new() { Width = ElementSize.Fixed(80), Height = ElementSize.Grow }),
            Box("grow", new() { Width = ElementSize.Grow with { Min = 50 }, Height = ElementSize.Grow })));
        Assert.Equal(50, Bounds(frame, "grow").Width);

        ElementFrame fit = Arrange(Box("empty", new() { Width = ElementSize.Fit with { Min = 120 }, Height = ElementSize.Fit with { Min = 30 } }));
        Assert.Equal(new DrawRect(0, 0, 120, 30), Bounds(fit, "empty"));
    }

    [Theory]
    [InlineData(false, 80)]
    [InlineData(true, 40)]
    public void ShrinkLetsAFitElementGoBelowItsContent(bool shrink, float expectedWidth)
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row) { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
            Box("fit", new() { Width = ElementSize.Fit with { Shrink = shrink }, Height = ElementSize.Grow },
                Box("content", new() { Width = ElementSize.Fixed(80), Height = ElementSize.Fixed(10) })),
            Box("fixed", new() { Width = ElementSize.Fixed(60), Height = ElementSize.Grow })));

        Assert.Equal(expectedWidth, Bounds(frame, "fit").Width);
    }

    [Fact]
    public void RowAlignmentMovesTheRunAlongAndEachChildAcross()
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row)
            {
                Width = ElementSize.Fixed(400), Height = ElementSize.Fixed(100),
                AlignX = ElementAlign.Center, AlignY = ElementAlign.End
            },
            Box("a", new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(40) }),
            Box("b", new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(20) })));

        Assert.Equal(new DrawRect(100, 60, 100, 40), Bounds(frame, "a"));
        Assert.Equal(new DrawRect(200, 80, 100, 20), Bounds(frame, "b"));
    }

    [Fact]
    public void ColumnAlignmentMovesTheRunDownAndEachChildAcross()
    {
        ElementFrame frame = Arrange(Box("column", new(Padding: 10)
            {
                Width = ElementSize.Fixed(300), Height = ElementSize.Fixed(300),
                AlignX = ElementAlign.End, AlignY = ElementAlign.Center
            },
            Box("a", new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(60) }),
            Box("b", new() { Width = ElementSize.Fixed(50), Height = ElementSize.Fixed(40) })));

        // Inner area 280 by 280; the run of 100 sits 90 down.
        Assert.Equal(new DrawRect(190, 100, 100, 60), Bounds(frame, "a"));
        Assert.Equal(new DrawRect(240, 160, 50, 40), Bounds(frame, "b"));
    }

    [Fact]
    public void AlignmentNeverPushesAnOverflowingRunBeforeTheStart()
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row)
            {
                Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(20), AlignX = ElementAlign.End
            },
            Box("wide", new() { Width = ElementSize.Fixed(150), Height = ElementSize.Fixed(20) })));

        Assert.Equal(0, Bounds(frame, "wide").X);
    }

    [Fact]
    public void SidesSetEachPaddingAndReplacePadding()
    {
        ElementFrame frame = Arrange(Box("box", new(Padding: 20)
            {
                Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(100), Sides = new ElementPadding(1, 2, 3, 4)
            },
            Box("inside", new() { Width = ElementSize.Grow, Height = ElementSize.Grow })));

        Assert.Equal(new DrawRect(1, 2, 96, 94), Bounds(frame, "inside"));
        Assert.Equal(ElementPadding.Symmetric(8, 4), new ElementPadding(8, 4, 8, 4));
        Assert.Equal(ElementPadding.All(5), new ElementLayout(Padding: 5).EffectivePadding);
    }

    [Fact]
    public void TextIsDrawnInsideItsOwnSides()
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("label", new ElementOptions
               {
                   Layout = new() { Sides = new ElementPadding(4, 2, 8, 6) },
                   Text = new ElementText("Hello", new TextStyle("Segoe UI", 10), Ink)
               }))
        {
        }

        using var layout = new UiLayout(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(ui.Complete(), 400, 300);
        DrawRect label = Bounds(frame, "label");
        DrawRect text = frame.Commands.OfType<TextBoxCommand>().Single().Bounds;
        Assert.Equal(new DrawRect(label.X + 4, label.Y + 2, label.Width - 12, label.Height - 8), text);
    }

    [Fact]
    public void AspectRatioTakesTheHeightFromTheWidth()
    {
        ElementFrame frame = Arrange(Box("row", new(ElementDirection.Row) { Width = ElementSize.Fixed(400), Height = ElementSize.Fit },
            Box("fixed", new() { Width = ElementSize.Fixed(200), AspectRatio = 2 }),
            Box("grow", new() { Width = ElementSize.Grow, AspectRatio = 1 })));

        Assert.Equal(new DrawRect(0, 0, 200, 100), Bounds(frame, "fixed"));
        Assert.Equal(new DrawRect(200, 0, 200, 200), Bounds(frame, "grow"));
        Assert.Equal(200, Bounds(frame, "row").Height);
    }

    [Fact]
    public void WrappedTextInARowGetsTheRowsLeftoverWidthAndItsMeasuredHeight()
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("row", new ElementOptions
               {
                   Layout = new(ElementDirection.Row) { Width = ElementSize.Fixed(200) }
               }))
        {
            using (ui.OpenElement("icon", new ElementOptions
                   {
                       Layout = new() { Width = ElementSize.Fixed(50), Height = ElementSize.Fixed(20) }
                   }))
            {
            }

            using (ui.OpenElement("text", new ElementOptions
                   {
                       Layout = new() { Width = ElementSize.Grow },
                       Text = new ElementText("one two three four five six seven", new TextStyle("Segoe UI", 10), Ink, Wrap: true)
                   }))
            {
            }
        }

        var measurer = new ApproximateTextMeasurer();
        using var layout = new UiLayout(measurer);
        ElementFrame frame = layout.Arrange(ui.Complete(), 400, 300);

        DrawRect text = Bounds(frame, "text");
        Assert.Equal(150, text.Width);
        float expected = measurer.Measure("one two three four five six seven", new TextStyle("Segoe UI", 10),
            TextShape.WrappedTo(150)).Height;
        Assert.Equal(expected, text.Height);
        Assert.True(expected > 13.5f, "The text should take more than one line at 150 wide.");
        Assert.Equal(expected, Bounds(frame, "row").Height);
    }

    public static TheoryData<ElementLayout> BadLayouts => new()
    {
        new ElementLayout { Width = ElementSize.Percent(1.5f) },
        new ElementLayout { Width = ElementSize.Percent(-0.1f) },
        new ElementLayout { Width = ElementSize.Grow with { Min = 100, Max = 50 } },
        new ElementLayout { Height = ElementSize.Fit with { Min = -1 } },
        new ElementLayout { Width = ElementSize.Grow with { Max = float.NaN } },
        new ElementLayout { AspectRatio = -1 },
        new ElementLayout { AspectRatio = float.PositiveInfinity },
        new ElementLayout { Sides = new ElementPadding(1.5f, 0, 0, 0) },
        new ElementLayout { Sides = new ElementPadding(0, -2, 0, 0) }
    };

    [Theory]
    [MemberData(nameof(BadLayouts))]
    public void OutOfRangeValuesThrow(ElementLayout layout)
    {
        using var adapter = new UiLayout(new ApproximateTextMeasurer());
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            adapter.Arrange([new ElementDescription("bad", new ElementOptions { Layout = layout }, [])], 400, 300));
    }

    [Fact]
    public void UnknownAlignmentThrows()
    {
        using var adapter = new UiLayout(new ApproximateTextMeasurer());
        Assert.Throws<ArgumentException>(() => adapter.Arrange(
            [new ElementDescription("bad", new ElementOptions { Layout = new() { AlignX = (ElementAlign)7 } }, [])], 400, 300));
    }

    [Fact]
    public void TheFrameDropsCommandsThatCantShowButKeepsElements()
    {
        var core = new FrameCore(new ApproximateTextMeasurer());
        IReadOnlyList<ElementDescription> rows = Rows(10);

        ElementFrame frame = core.Arrange(rows, 400, 300, 96, null);

        // Rows are 100 tall in a 300 viewport: rows 0 to 2 show, row 3 starts at the bottom edge.
        Assert.Equal(11, frame.Elements.Count);
        Assert.Equal(3, frame.Commands.OfType<RoundedRectangleCommand>().Count());
        Assert.Equal(frame.Commands.Count, frame.CommandSources.Count);
        Assert.Equal(["/n4:list/n5:row-0", "/n4:list/n5:row-1", "/n4:list/n5:row-2"],
            frame.CommandSources.Where(s => s.ElementPath.Contains("row")).Select(s => s.ElementPath).Distinct());
    }

    [Fact]
    public void TheFrameKeepsAnElementThePresentationMovesIntoView()
    {
        var core = new FrameCore(new ApproximateTextMeasurer());
        ElementFrame frame = core.Arrange(Rows(10), 400, 300, 96, arranged => arranged with
        {
            Commands = arranged.Commands
                .Select(c => c is RoundedRectangleCommand { Bounds.Y: >= 900 } last
                    ? last with { Bounds = last.Bounds with { Y = 0 } }
                    : c)
                .ToList()
        });

        Assert.Equal(4, frame.Commands.OfType<RoundedRectangleCommand>().Count());
    }

    [Fact]
    public void TheFrameDropsCommandsOutsideAClipAndKeepsTheClipBalanced()
    {
        var ui = new UiBuilder();
        using (ui.OpenElement("clip", new ElementOptions
               {
                   Layout = new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
                   Clip = new ElementClip()
               }))
        {
            using (ui.OpenElement("inside", new ElementOptions
                   {
                       Layout = new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
                       Background = new ElementBackground(Ink)
                   }))
            {
            }

            using (ui.OpenElement("below", new ElementOptions
                   {
                       Layout = new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(50) },
                       Background = new ElementBackground(Ink)
                   }))
            {
            }
        }

        var core = new FrameCore(new ApproximateTextMeasurer());
        ElementFrame frame = core.Arrange(ui.Complete(), 400, 300, 96, null);

        Assert.Single(frame.Commands.OfType<RoundedRectangleCommand>());
        Assert.Single(frame.Commands.OfType<PushClipCommand>());
        Assert.Single(frame.Commands.OfType<PopClipCommand>());
    }

    private static IReadOnlyList<ElementDescription> Rows(int count)
    {
        var rows = new List<ElementDescription>();
        for (int index = 0; index < count; index++)
        {
            rows.Add(new ElementDescription($"row-{index}", new ElementOptions
            {
                Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Fixed(100) },
                Background = new ElementBackground(Ink)
            }, []));
        }

        return [new ElementDescription("list", new ElementOptions { Layout = new() { Width = ElementSize.Grow } }, rows)];
    }

    private static ElementDescription Box(string id, ElementLayout layout, params ElementDescription[] children) =>
        new(id, new ElementOptions { Layout = layout }, children);

    private static ElementFrame Arrange(ElementDescription root)
    {
        using var layout = new UiLayout(new ApproximateTextMeasurer());
        return layout.Arrange([root], 400, 300);
    }

    private static DrawRect Bounds(ElementFrame frame, string id) => frame.Elements.Single(e => e.Id == id).Bounds;
}
