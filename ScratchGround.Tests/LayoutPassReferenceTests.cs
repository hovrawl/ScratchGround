namespace ScratchGround.Tests;

/// <summary>
/// Checks ScratchGround's own layout pass against the layout it replaced (Clay.Net through the old adapter, kept as
/// <see cref="ClayReferenceLayout"/>): over many generated descriptions every element must get the same bounds, in the
/// same paint order, with the same drawing commands, and a description one rejects the other must reject the same way.
/// </summary>
public sealed class LayoutPassReferenceTests
{
    private const float Tolerance = 0.001f;
    private static readonly TextStyle Style = new("Segoe UI", 12);
    private static readonly DrawColor Ink = new(0.1f, 0.1f, 0.1f);

    [Theory]
    [InlineData(1, 1000)]
    [InlineData(2, 1000)]
    [InlineData(3, 1000)]
    [InlineData(4, 1000)]
    public void GeneratedDescriptionsMatchTheReference(int seed, int cases)
    {
        var measurer = new ApproximateTextMeasurer();
        using var reference = new ClayReferenceLayout(measurer);
        using var layout = new UiLayout(measurer);
        var random = new Random(seed);
        int compared = 0;
        for (int index = 0; index < cases; index++)
        {
            IReadOnlyList<ElementDescription> roots = Generate(random);
            float width = random.Next(1, 4) switch { 1 => 320, 2 => 844, _ => random.Next(40, 1400) };
            float height = random.Next(1, 3) == 1 ? 640 : random.Next(40, 1000);
            if (Compare(reference, layout, roots, width, height, $"seed {seed} case {index}"))
            {
                compared++;
            }
        }

        // Most cases must lay out; the rest check that both reject the same descriptions.
        Assert.True(compared > cases / 2, $"Only {compared} of {cases} cases laid out.");
    }

    [Fact]
    public void BuilderPathMatchesTheReference()
    {
        var measurer = new ApproximateTextMeasurer();
        using var reference = new ClayReferenceLayout(measurer);
        using var layout = new UiLayout(measurer);
        var random = new Random(99);
        for (int index = 0; index < 100; index++)
        {
            IReadOnlyList<ElementDescription> roots = Generate(random);
            ElementFrame? expected = TryArrange(() => reference.Arrange(Builder(roots), 600, 500), out Exception? expectedError);
            ElementFrame? actual = TryArrange(() => layout.Arrange(Builder(roots), 600, 500), out Exception? actualError);
            AssertSame(expected, expectedError, actual, actualError, $"builder case {index}");
        }
    }

    [Fact]
    public void ResponsiveDemoMatchesTheReferenceAtPhoneAndDesktopSizes()
    {
        var measurer = new ApproximateTextMeasurer();
        using var reference = new ClayReferenceLayout(measurer);
        using var layout = new UiLayout(measurer);
        foreach ((float width, float height) in new[] { (320f, 640f), (390f, 844f), (844f, 390f), (1280f, 800f) })
        {
            var state = new ScratchGround.Web.Scenes.DemoState("tests");
            IReadOnlyList<ElementDescription> roots = DemoRoots(state, width, height);
            Assert.True(Compare(reference, layout, roots, width, height, $"demo {width}x{height}"));
        }
    }

    [Fact]
    public void NestedFloatingWithALowerZIndexIsPlacedOnItsParent()
    {
        // The reference placed floating roots in z order, so a floating child painted below its floating parent was
        // placed against the parent's box from an earlier pass (none, on the first). The pass places in tree order.
        var ui = new UiBuilder();
        using (ui.OpenElement("menu", new ElementOptions
               {
                   Layout = new() { Width = ElementSize.Fixed(100), Height = ElementSize.Fixed(80) },
                   Floating = new ElementFloating(OffsetX: 50, OffsetY: 40, ZIndex: 5)
               }))
        {
            using (ui.OpenElement("tip", new ElementOptions
                   {
                       Layout = new() { Width = ElementSize.Fixed(20), Height = ElementSize.Fixed(10) },
                       Floating = new ElementFloating(ElementPoint: ElementAnchor.LeftTop, ParentPoint: ElementAnchor.RightBottom,
                           ZIndex: 1)
                   }))
            {
            }
        }

        using var layout = new UiLayout(new ApproximateTextMeasurer());
        ElementFrame frame = layout.Arrange(ui.Complete(), 400, 300);
        DrawRect tip = frame.Elements.Single(e => e.Id == "tip").Bounds;
        Assert.Equal(new DrawRect(150, 120, 20, 10), tip);
    }

    private static IReadOnlyList<ElementDescription> DemoRoots(ScratchGround.Web.Scenes.DemoState state, float width,
        float height)
    {
        var ui = new UiBuilder { Viewport = new UiViewport(width, height) };
        ScratchGround.Web.Scenes.DemoScene.Describe(ui, state);
        return ui.Complete();
    }

    private static bool Compare(ClayReferenceLayout reference, UiLayout layout, IReadOnlyList<ElementDescription> roots,
        float width, float height, string label)
    {
        ElementFrame? expected = TryArrange(() => reference.Arrange(roots, width, height), out Exception? expectedError);
        ElementFrame? actual = TryArrange(() => layout.Arrange(roots, width, height), out Exception? actualError);
        AssertSame(expected, expectedError, actual, actualError, label);
        return expected is not null;
    }

    private static void AssertSame(ElementFrame? expected, Exception? expectedError, ElementFrame? actual,
        Exception? actualError, string label)
    {
        if (expectedError is not null && actualError is null && RelaxedSince03(expectedError))
        {
            // Wrapped text the reference rejected (a narrow computed width, or a row or Fit-width ancestor) lays out
            // since 0.3.0.
            return;
        }

        if (expectedError is not null || actualError is not null)
        {
            Assert.True(expectedError is not null && actualError is not null,
                $"{label}: reference threw {expectedError?.GetType().Name ?? "nothing"} ({expectedError?.Message}), " +
                $"pass threw {actualError?.GetType().Name ?? "nothing"} ({actualError?.Message}).");
            Assert.Equal(expectedError!.GetType(), actualError!.GetType());
            return;
        }

        Assert.Equal(expected!.Viewport, actual!.Viewport);
        Assert.Equal(expected.Elements.Count, actual.Elements.Count);
        for (int index = 0; index < expected.Elements.Count; index++)
        {
            ArrangedElement want = expected.Elements[index];
            ArrangedElement got = actual.Elements[index];
            Assert.Equal(want.Path, got.Path);
            Assert.True(Near(want.Bounds, got.Bounds),
                $"{label}: {want.Path} reference {want.Bounds}, pass {got.Bounds}.");
            Assert.Equal(want.ClipAncestors, got.ClipAncestors);
        }

        Assert.Equal(expected.Commands.Count, actual.Commands.Count);
        for (int index = 0; index < expected.Commands.Count; index++)
        {
            DrawCommand want = expected.Commands[index];
            DrawCommand got = actual.Commands[index];
            Assert.Equal(want.GetType(), got.GetType());
            if (!Near(Bounds(want), Bounds(got)))
            {
                Assert.Fail($"{label}: command {index} ({want.GetType().Name}) reference {Bounds(want)}, pass {Bounds(got)}.");
            }
        }

        Assert.Equal(expected.CommandSources, actual.CommandSources);
    }

    private static bool RelaxedSince03(Exception error) =>
        error is ArgumentOutOfRangeException { ParamName: "wrapped content width" } ||
        (error is NotSupportedException && error.Message.StartsWith("Wrapped Fit/Grow text", StringComparison.Ordinal)) ||
        (error is InvalidOperationException && error.Message.StartsWith("Wrapped text changed width", StringComparison.Ordinal));

    private static DrawRect Bounds(DrawCommand command) => command switch
    {
        RoundedRectangleCommand c => c.Bounds,
        RoundedBorderCommand c => c.Bounds,
        TextBoxCommand c => c.Bounds,
        PushClipCommand c => c.Bounds,
        _ => default
    };

    private static bool Near(DrawRect a, DrawRect b) =>
        Math.Abs(a.X - b.X) <= Tolerance && Math.Abs(a.Y - b.Y) <= Tolerance &&
        Math.Abs(a.Width - b.Width) <= Tolerance && Math.Abs(a.Height - b.Height) <= Tolerance;

    private static ElementFrame? TryArrange(Func<ElementFrame> arrange, out Exception? error)
    {
        try
        {
            error = null;
            return arrange();
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException
                                              or NotSupportedException)
        {
            error = exception;
            return null;
        }
    }

    private static UiBuilder Builder(IReadOnlyList<ElementDescription> roots)
    {
        var ui = new UiBuilder();
        foreach (ElementDescription root in roots)
        {
            Open(ui, root);
        }

        return ui;
    }

    private static void Open(UiBuilder ui, ElementDescription description)
    {
        using (ui.OpenElement(description.Id, description.Options))
        {
            foreach (ElementDescription child in description.Children)
            {
                Open(ui, child);
            }
        }
    }

    private static IReadOnlyList<ElementDescription> Generate(Random random)
    {
        int count = random.Next(1, 4);
        var roots = new List<ElementDescription>(count);
        for (int index = 0; index < count; index++)
        {
            roots.Add(Element(random, $"r{index}", depth: 0, floatingZ: 0, columnChain: true));
        }

        return roots;
    }

    private static ElementDescription Element(Random random, string id, int depth, short floatingZ, bool columnChain)
    {
        bool leaf = depth >= 4 || random.Next(4) == 0;
        bool text = leaf && random.Next(2) == 0;
        var direction = random.Next(2) == 0 ? ElementDirection.Row : ElementDirection.Column;
        ElementSize width = Size(random);
        ElementSize height = Size(random);

        ElementFloating? floating = null;
        if (random.Next(9) == 0)
        {
            // Floating z never drops below an enclosing floating element's, as the reference placed in z order.
            short z = (short)(floatingZ + random.Next(0, 3));
            floating = new ElementFloating(
                random.Next(2) == 0 ? FloatingAttach.Parent : FloatingAttach.Root,
                (ElementAnchor)random.Next(9),
                (ElementAnchor)random.Next(9),
                random.Next(-30, 31),
                random.Next(-30, 31),
                z);
            floatingZ = z;
        }

        ElementClip? clip = random.Next(5) == 0
            ? new ElementClip(random.Next(2) == 0, random.Next(2) == 0, random.Next(0, 40), random.Next(0, 40))
            : null;

        ElementText? label = null;
        if (text)
        {
            // Wrapped Fit and Grow text needs a chain of Fixed or Grow columns above it, and room inside its padding.
            bool wrap = random.Next(3) == 0 && (columnChain || width.Mode == ElementSizeMode.Fixed);
            string content = string.Join(' ', Enumerable.Range(0, random.Next(1, 12)).Select(i => new string('w', 1 + (i * 7 + random.Next(5)) % 9)));
            label = new ElementText(content, Style, Ink, Wrap: wrap);
        }

        var options = new ElementOptions
        {
            Layout = new ElementLayout(direction, random.Next(4) == 0 ? 0 : random.Next(0, 13), random.Next(3) == 0 ? 0 : random.Next(0, 11))
            {
                Width = width,
                Height = height
            },
            Background = random.Next(3) == 0 ? new ElementBackground(Ink, random.Next(0, 6)) : null,
            Border = random.Next(5) == 0 ? new ElementBorder(Ink, random.Next(0, 3), random.Next(0, 4)) : null,
            Clip = clip,
            Floating = floating,
            Text = label
        };

        var children = new List<ElementDescription>();
        if (!leaf)
        {
            bool childChain = columnChain && direction == ElementDirection.Column &&
                              width.Mode is ElementSizeMode.Fixed or ElementSizeMode.Grow;
            int childCount = random.Next(0, 5);
            for (int index = 0; index < childCount; index++)
            {
                children.Add(Element(random, random.Next(4) == 0 ? null! : $"c{index}", depth + 1, floatingZ, childChain));
            }
        }

        return new ElementDescription(id, options, children);
    }

    private static ElementSize Size(Random random) => random.Next(6) switch
    {
        0 or 1 => ElementSize.Fit,
        2 or 3 => ElementSize.Grow,
        4 => ElementSize.Fixed(random.Next(0, 4) == 0 ? 0 : random.Next(1, 300)),
        _ => ElementSize.Fixed(random.Next(1, 60) + 0.5f)
    };
}
