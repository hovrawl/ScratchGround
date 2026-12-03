using ScratchGround;

namespace ScratchGround.Tests;

public sealed class DrawingPrimitiveTests
{
    private static readonly DrawColor Ink = new(.8f, .4f, .2f);

    [Fact]
    public void ClipScopesMustBeBalancedAndHaveFiniteNonNegativeBounds()
    {
        DrawingClipScope.Validate(
        [
            new PushClipCommand(new(0, 0, 100, 100)),
            new PushClipCommand(new(10, 10, 40, 40)),
            new PopClipCommand(),
            new PopClipCommand()
        ]);

        Assert.Throws<InvalidOperationException>(() => DrawingClipScope.Validate([new PopClipCommand()]));
        Assert.Throws<InvalidOperationException>(() => DrawingClipScope.Validate([new PushClipCommand(new(0, 0, 1, 1))]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DrawingClipScope.Validate([new PushClipCommand(new(0, 0, float.NaN, 1)), new PopClipCommand()]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DrawingClipScope.Validate([new PushClipCommand(new(0, 0, -1, 1)), new PopClipCommand()]));
    }

    [Fact]
    public void PresentationTransformsLineAndClipCommandsAndPreservesProvenance()
    {
        ArrangedElement root = new("root", "root", new(10, 20, 100, 50), new());
        ArrangedElement viewport = new("root/viewport", "viewport", new(12, 22, 80, 40), new());
        DrawCommand[] commands =
        [
            new LineSegmentCommand(20, 25, 90, 45, 2, Ink),
            new PushClipCommand(viewport.Bounds),
            new PopClipCommand()
        ];
        DrawCommandSource[] sources =
        [
            new(viewport.Path),
            new(viewport.Path),
            new(viewport.Path)
        ];
        var frame = new ElementFrame(new(0, 0, 200, 100), commands, [root, viewport])
        {
            CommandSources = sources
        };

        ElementFrame translated = ElementPresentation.TranslateSubtree(frame, root.Path, 5, -3);

        Assert.Equal(new LineSegmentCommand(25, 22, 95, 42, 2, Ink), translated.Commands[0]);
        Assert.Equal(new PushClipCommand(new(17, 19, 80, 40)), translated.Commands[1]);
        Assert.Equal(sources, translated.CommandSources);

        ElementFrame mapped = ElementPresentation.MapSubtreeToBounds(frame, root.Path, new(100, 200, 200, 100));

        Assert.Equal(new LineSegmentCommand(120, 210, 260, 250, 4, Ink), mapped.Commands[0]);
        Assert.Equal(new PushClipCommand(new(104, 204, 160, 80)), mapped.Commands[1]);
        Assert.Equal(sources, mapped.CommandSources);
    }
}
