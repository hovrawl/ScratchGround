using ScratchGround;

namespace ScratchGround.Tests;

public class ElementAddressTests
{
    private static readonly DrawColor Blue = new(.2f, .4f, .8f);

    private sealed class Measuring : ITextMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * 10, 20);
    }

    [Fact]
    public void AddressesAreOrdinalHierarchicalValuesAndRejectInvalidSegments()
    {
        ElementAddress address = ElementAddress.Root("panel").Child("title");
        ElementAddress equivalent = ElementAddress.Root(new string("panel".ToCharArray())).Child("title");

        Assert.Equal(address, equivalent);
        Assert.Equal(address.GetHashCode(), equivalent.GetHashCode());
        Assert.NotEqual(address, ElementAddress.Root("panel/title"));
        Assert.NotEqual(address, ElementAddress.Root("other").Child("title"));
        Assert.Throws<ArgumentException>(() => ElementAddress.Root(""));
        Assert.Throws<ArgumentException>(() => ElementAddress.Root(" \t"));
        Assert.Throws<ArgumentException>(() => ElementAddress.Root(null!));
        Assert.Throws<ArgumentException>(() => ElementAddress.Root("panel").Child(null!));
    }

    [Fact]
    public void RepeatedLocalIdsResolveByParentAndRemainStableWhenSiblingsReorder()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementAddress leftAddress = ElementAddress.Root("root").Child("left").Child("item");
        ElementAddress rightAddress = ElementAddress.Root("root").Child("right").Child("item");
        ElementFrame first = adapter.Arrange(GroupedTargets(), 100, 50);

        ArrangedElement firstLeft = Assert.IsType<ArrangedElement>(first.FindElement(leftAddress));
        ArrangedElement firstRight = Assert.IsType<ArrangedElement>(first.FindElement(rightAddress));
        Assert.Equal("item", firstLeft.Id);
        Assert.Equal("item", firstRight.Id);
        Assert.NotEqual(firstLeft.Path, firstRight.Path);
        Assert.NotEqual(leftAddress, rightAddress);

        ElementFrame reordered = adapter.Arrange(GroupedTargets(reverse: true), 100, 50);
        ArrangedElement reorderedLeft = Assert.IsType<ArrangedElement>(reordered.FindElement(leftAddress));
        Assert.Equal(firstLeft.Path, reorderedLeft.Path);
        Assert.NotEqual(firstLeft.Bounds.X, reorderedLeft.Bounds.X);
    }

    [Fact]
    public void SpecialCharactersAndUnicodeRemainUnambiguousInNamedAddresses()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder builder = new();
        using (builder.OpenElement("a/b:🙂", FixedInteractive()))
        {
            using (builder.OpenElement("title", FixedInteractive())) { }
        }

        using (builder.OpenElement("a", FixedInteractive()))
        {
            using (builder.OpenElement("b:🙂/title", FixedInteractive())) { }
        }

        ElementFrame frame = adapter.Arrange(builder.Complete(), 100, 50);
        ElementAddress firstAddress = ElementAddress.Root("a/b:🙂").Child("title");
        ElementAddress secondAddress = ElementAddress.Root("a").Child("b:🙂/title");

        ArrangedElement first = Assert.IsType<ArrangedElement>(frame.FindElement(firstAddress));
        ArrangedElement second = Assert.IsType<ArrangedElement>(frame.FindElement(secondAddress));
        Assert.NotEqual(first.Path, second.Path);
        Assert.NotSame(first, second);
    }

    [Fact]
    public void AddressFindsPresentedElementAndHitTestingUsesItsMovedBounds()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementAddress address = ElementAddress.Root("root").Child("left").Child("item");
        ElementFrame resting = adapter.Arrange(GroupedTargets(), 160, 50);
        ArrangedElement restingTarget = Assert.IsType<ArrangedElement>(resting.FindElement(address));
        ElementFrame presented = ElementPresentation.TranslateSubtree(resting, restingTarget.Path, 80, 0);
        ArrangedElement presentedTarget = Assert.IsType<ArrangedElement>(presented.FindElement(address));

        Assert.Equal(80, presentedTarget.Bounds.X);
        Assert.Equal(restingTarget.Bounds.X, resting.FindElement(address)!.Bounds.X);
        Assert.Equal(presentedTarget.Path, presented.HitTest(100, 20)?.Path);
        Assert.Null(presented.HitTest(20, 20));
        Assert.Equal(resting.CommandSources, presented.CommandSources);
    }

    [Fact]
    public void AnonymousAncestorCannotBeAddressedButNamedChildPathRemainsAvailable()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        UiBuilder builder = new();
        using (builder.OpenElement(null))
        {
            using (builder.OpenElement("item", FixedInteractive())) { }
        }

        ElementFrame frame = adapter.Arrange(builder.Complete(), 80, 40);
        ArrangedElement child = Assert.Single(frame.Elements, element => element.Id == "item");

        Assert.Null(frame.FindElement(ElementAddress.Root("item")));
        Assert.StartsWith("/a0/", child.Path, StringComparison.Ordinal);
        Assert.Same(child, frame.Elements.Single(element => element.Path == child.Path));
    }

    [Fact]
    public void ReparentingChangesAddressAndMissingTargetsReturnNull()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementAddress oldAddress = ElementAddress.Root("root").Child("left").Child("item");
        ElementAddress newAddress = ElementAddress.Root("root").Child("right").Child("item");
        ElementFrame before = adapter.Arrange(OneGroup("left"), 80, 40);
        ElementFrame after = adapter.Arrange(OneGroup("right"), 80, 40);

        Assert.NotNull(before.FindElement(oldAddress));
        Assert.Null(before.FindElement(newAddress));
        Assert.Null(after.FindElement(oldAddress));
        Assert.NotNull(after.FindElement(newAddress));
        Assert.Null(after.FindElement(ElementAddress.Root("missing")));
    }

    [Fact]
    public void AmbiguousManualFrameFailsInsteadOfChoosingAnElement()
    {
        using var adapter = new ClayLayoutAdapter(new Measuring());
        ElementAddress address = ElementAddress.Root("root").Child("left").Child("item");
        ElementFrame arranged = adapter.Arrange(GroupedTargets(), 100, 50);
        ArrangedElement item = Assert.IsType<ArrangedElement>(arranged.FindElement(address));
        ElementFrame ambiguous = arranged with { Elements = [item, item] };

        Assert.Throws<InvalidOperationException>(() => ambiguous.FindElement(address));
    }

    private static IReadOnlyList<ElementDescription> GroupedTargets(bool reverse = false)
    {
        UiBuilder builder = new();
        using (builder.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Row) { Width = ElementSize.Grow, Height = ElementSize.Grow }
               }))
        {
            if (reverse)
            {
                AddGroup(builder, "right");
                AddGroup(builder, "left");
            }
            else
            {
                AddGroup(builder, "left");
                AddGroup(builder, "right");
            }
        }

        return builder.Complete();
    }

    private static IReadOnlyList<ElementDescription> OneGroup(string parentId)
    {
        UiBuilder builder = new();
        using (builder.OpenElement("root", new()
               {
                   Layout = new(ElementDirection.Row) { Width = ElementSize.Grow, Height = ElementSize.Grow }
               }))
        {
            AddGroup(builder, parentId);
        }

        return builder.Complete();
    }

    private static void AddGroup(UiBuilder builder, string parentId)
    {
        using (builder.OpenElement(parentId, new()
               {
                   Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(40) }
               }))
        {
            using (builder.OpenElement("item", FixedInteractive())) { }
        }
    }

    private static ElementOptions FixedInteractive() => new()
    {
        Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(40) },
        Background = new(Blue),
        Interaction = new("select")
    };
}
