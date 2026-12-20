using ScratchGround;

namespace ScratchGround.Tests;

public class ElementBuilderTests
{
    [Fact]
    public void ConfigurationAndChildOrderBelongToTheirElement()
    {
        UiBuilder ui = new();
        ElementOptions options = new()
        {
            Layout = new(ElementDirection.Row, Padding: 12.5f, Gap: 8),
            Background = new(new(.2f, .3f, .4f), Radius: 10),
            Text = new("Parent 日本語", new("Segoe UI", 16), new(1, 1, 1), Wrap: true)
        };
        using (ui.OpenElement("panel", options))
        {
            using (ui.OpenElement("first")) { }
            using (ui.OpenElement("second")) { }
        }

        ElementDescription root = Assert.Single(ui.Complete());
        Assert.Equal("panel", root.Id);
        Assert.Same(options, root.Options);
        Assert.Equal(new[] { "first", "second" }, root.Children.Select(child => child.Id));
        Assert.All(root.Children, child => Assert.Null(child.Options.Background));
        Assert.All(root.Children, child => Assert.Null(child.Options.Text));
    }

    [Fact]
    public void NestedScopeRestoresParentAndThenRoot()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("panel"))
        {
            using (ui.OpenElement("row"))
            {
                using (ui.OpenElement("label")) { }
            }
            using (ui.OpenElement("footer")) { }
        }
        using (ui.OpenElement("overlay")) { }

        var roots = ui.Complete();
        Assert.Equal(2, roots.Count);
        Assert.Equal("label", Assert.Single(roots[0].Children[0].Children).Id);
        Assert.Equal("footer", roots[0].Children[1].Id);
        Assert.Equal("overlay", roots[1].Id);
    }

    [Fact]
    public void ExceptionUnwindingRestoresParent()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("panel"))
        {
            Assert.Throws<InvalidOperationException>((Action)(() =>
            {
                using (ui.OpenElement("child"))
                {
                    throw new InvalidOperationException("Application authoring failed.");
                }
            }));
            using (ui.OpenElement("sibling")) { }
        }

        Assert.Equal(new[] { "child", "sibling" },
            Assert.Single(ui.Complete()).Children.Select(child => child.Id));
    }

    [Fact]
    public void CopiedScopeReferenceCanOnlyCloseOnce()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("parent"))
        {
            IDisposable scope = ui.OpenElement("child");
            IDisposable alias = scope;
            scope.Dispose();
            alias.Dispose();
            using (ui.OpenElement("sibling")) { }
        }
        Assert.Equal(2, Assert.Single(ui.Complete()).Children.Count);
    }

    [Fact]
    public void OutOfOrderCloseFailsWithoutCorruptingStack()
    {
        UiBuilder ui = new();
        IDisposable parent = ui.OpenElement("parent");
        IDisposable child = ui.OpenElement("child");
        Assert.Throws<InvalidOperationException>(() => parent.Dispose());
        child.Dispose();
        parent.Dispose();
        Assert.Single(Assert.Single(ui.Complete()).Children);
    }

    [Fact]
    public void IncompletePassCanBeFinishedAfterClosingScopes()
    {
        UiBuilder ui = new();
        IDisposable scope = ui.OpenElement("panel");
        Assert.Throws<InvalidOperationException>(() => ui.Complete());
        scope.Dispose();
        Assert.Single(ui.Complete());
    }

    [Fact]
    public void CompletedPassRejectsFurtherAuthoring()
    {
        UiBuilder ui = new();
        Assert.Empty(ui.Complete());
        Assert.Throws<InvalidOperationException>(() => ui.OpenElement("late"));
        Assert.Throws<InvalidOperationException>(() => ui.Complete());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\t")]
    public void EmptyIdsAreRejectedWithoutAddingNodes(string id)
    {
        UiBuilder ui = new();
        Assert.Throws<ArgumentException>(() => ui.OpenElement(id));
        Assert.Empty(ui.Complete());
    }

    [Fact]
    public void DuplicateSiblingIdsAreRejectedAtRootAndWithinParents()
    {
        UiBuilder ui = new();
        using (ui.OpenElement("panel"))
        {
            using (ui.OpenElement("label")) { }
            Assert.Throws<ArgumentException>(() => ui.OpenElement("label"));
        }
        Assert.Throws<ArgumentException>(() => ui.OpenElement("panel"));
        Assert.Single(Assert.Single(ui.Complete()).Children);
    }

    [Fact]
    public void AppFunctionsCanReuseLocalIdsUnderDistinctParents()
    {
        UiBuilder ui = new();
        AddLabelledElement(ui, "first", "One");
        AddLabelledElement(ui, "second", "Two");

        var roots = ui.Complete();
        Assert.Equal("label", Assert.Single(roots[0].Children).Id);
        Assert.Equal("label", Assert.Single(roots[1].Children).Id);
        Assert.Equal("One", roots[0].Children[0].Options.Text!.Value.Content);
        Assert.Equal("Two", roots[1].Children[0].Options.Text!.Value.Content);
    }

    [Fact]
    public void AnonymousLayoutNodesCanRepeatAndSnapshotsAreReadOnly()
    {
        UiBuilder ui = new();
        using (ui.OpenElement()) { }
        using (ui.OpenElement()) { }
        var roots = ui.Complete();
        Assert.Equal(2, roots.Count);
        Assert.All(roots, root => Assert.Null(root.Id));
        Assert.Throws<NotSupportedException>(() => ((IList<ElementDescription>)roots).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<ElementDescription>)roots[0].Children).Clear());
    }

    [Fact]
    public void IdentityDoesNotDependOnLabelOrChildOrderAcrossPasses()
    {
        UiBuilder first = new();
        AddLabelledElement(first, "save", "Save");
        AddLabelledElement(first, "cancel", "Cancel");
        UiBuilder next = new();
        AddLabelledElement(next, "cancel", "Annuler");
        AddLabelledElement(next, "save", "Enregistrer");

        Assert.Equal(first.Complete()[0].Id, next.Complete()[1].Id);
    }

    private static void AddLabelledElement(UiBuilder ui, string id, string label)
    {
        using (ui.OpenElement(id, new() { Background = new(new(.2f, .3f, .4f)) }))
        {
            using (ui.OpenElement("label", new()
            {
                Text = new(label, new("Segoe UI", 16), new(1, 1, 1))
            })) { }
        }
    }
}
