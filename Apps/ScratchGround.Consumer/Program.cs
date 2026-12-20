using ScratchGround;

if (typeof(ClayLayoutAdapter).Assembly.GetName().Name != "ScratchGround.Ui.Core" ||
    typeof(WindowsUiHost).Assembly.GetName().Name != "ScratchGround.Ui")
{
    throw new InvalidOperationException("The layout or host API did not come from the expected library assemblies.");
}

var renderer = new AccentBorderRenderer();
using var layout = new ClayLayoutAdapter(new FixedTextMeasurer(), renderer);
UiBuilder builder = new();
using (builder.OpenElement("root", new()
       {
           Layout = new(ElementDirection.Row) { Width = ElementSize.Grow, Height = ElementSize.Grow }
       }))
{
    AddItemGroup(builder, "left");
    AddItemGroup(builder, "right");
}

ElementAddress selectedAddress = ElementAddress.Root("root").Child("left").Child("item");
ElementAddress siblingAddress = ElementAddress.Root("root").Child("right").Child("item");
ElementFrame arranged = layout.Arrange(builder.Complete(), 100, 80);
IReadOnlyList<RoundedBorderCommand> borders = arranged.Commands.OfType<RoundedBorderCommand>()
    .Where(border => border.Color == new DrawColor(0, 1, 1)).ToArray();
IReadOnlyList<RoundedBorderCommand> overlays = arranged.Commands.OfType<RoundedBorderCommand>()
    .Where(border => border.Color == new DrawColor(1, 1, 0)).ToArray();
IReadOnlyList<RoundedRectangleCommand> underlays = arranged.Commands.OfType<RoundedRectangleCommand>()
    .Where(command => command.Color == new DrawColor(1, 0, 0)).ToArray();
if (arranged.Commands.Count != arranged.CommandSources.Count || borders.Count != 2 || overlays.Count != 2 ||
    underlays.Count != 2)
{
    throw new InvalidOperationException("The custom aspect renderer, paint commands, or command provenance failed.");
}

ArrangedElement target = arranged.FindElement(selectedAddress)
                         ?? throw new InvalidOperationException("The named target was not resolved.");
ArrangedElement sibling = arranged.FindElement(siblingAddress)
                          ?? throw new InvalidOperationException(
                              "The repeated local ID was not resolved under its other parent.");
ElementFrame presented = ElementPresentation.TranslateSubtree(arranged, target.Path, 0, 30);
if (arranged.HitTest(10, 10)?.Path != target.Path || presented.HitTest(10, 55)?.Path != target.Path ||
    presented.HitTest(10, 10) is not null ||
    presented.FindElement(selectedAddress)?.Bounds.Y != target.Bounds.Y + 30 ||
    presented.FindElement(siblingAddress)?.Bounds != sibling.Bounds)
{
    throw new InvalidOperationException("The selected subtree's presentation and hit-testing are not aligned.");
}

var boundsTransition = new BoundsTransition(target.Bounds, .5, progress => progress);
boundsTransition.Retarget(new(target.Bounds.X + 20, target.Bounds.Y + 30, target.Bounds.Width, target.Bounds.Height),
    0);
if (!boundsTransition.Advance(.25))
{
    throw new InvalidOperationException("The bounds transition did not remain active halfway through its duration.");
}

ElementFrame animated = ElementPresentation.MapSubtreeToBounds(arranged, target.Path, boundsTransition.Value);
if (animated.FindElement(selectedAddress)?.Bounds != boundsTransition.Value ||
    animated.FindElement(siblingAddress)?.Bounds != sibling.Bounds ||
    animated.HitTest(boundsTransition.Value.X + 10, boundsTransition.Value.Y + 20)?.Path != target.Path)
{
    throw new InvalidOperationException("Bounds motion did not map only the selected subtree and its hit target.");
}

var scaleCurve = new ScalarKeyframeCurve(1,
[
    new(.25f, .8f, progress => progress),
    new(.75f, 1.2f, progress => progress * progress),
    new(1, 1, Easing.OutCubic)
]);
float scale = scaleCurve.Evaluate(.5f);
float pulseWidth = target.Bounds.Width * scale;
float pulseHeight = target.Bounds.Height * scale;
DrawRect pulseBounds = new(target.Bounds.X + (target.Bounds.Width - pulseWidth) / 2,
    target.Bounds.Y + (target.Bounds.Height - pulseHeight) / 2, pulseWidth, pulseHeight);
ElementFrame pulsed = ElementPresentation.MapSubtreeToBounds(arranged, target.Path, pulseBounds);
if (pulsed.FindElement(selectedAddress)?.Bounds != pulseBounds ||
    pulsed.FindElement(siblingAddress)?.Bounds != sibling.Bounds ||
    pulsed.HitTest(pulseBounds.X + pulseBounds.Width / 2, pulseBounds.Y + pulseBounds.Height / 2)?.Path != target.Path)
{
    throw new InvalidOperationException("The custom keyframe curve did not present and hit-test the selected subtree.");
}

ScalarTransition transition = new(0, 1, progress => progress * progress);
transition.Retarget(1, 0);
if (!transition.Advance(.5) || Math.Abs(transition.Value - .25f) > .001f)
{
    throw new InvalidOperationException("The caller-supplied easing function was not applied.");
}

// 1x1 opaque red PNG to verify WIC CoCreateInstance + decoding under Native AOT.
ReadOnlySpan<byte> oneByOnePng =
[
    0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
    0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
    0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
    0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
    0x89, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x44, 0x41,
    0x54, 0x78, 0x9C, 0x63, 0xF8, 0xCF, 0xC0, 0xF0,
    0x1F, 0x00, 0x05, 0x00, 0x01, 0xFF, 0x89, 0x99,
    0x3D, 0x1D, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45,
    0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82
];
PixelImage decoded = WindowsImageDecoder.Decode(oneByOnePng);
if (decoded.Width != 1 || decoded.Height != 1 || decoded.Pixels.Length != 4)
{
    throw new InvalidOperationException("WIC image decoding failed.");
}

Console.WriteLine("Library consumer checks passed.");

static void AddItemGroup(UiBuilder builder, string groupId)
{
    using (builder.OpenElement(groupId, new()
           {
               Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(40) }
           }))
    {
        using (builder.OpenElement("item", new()
               {
                   Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(30) },
                   Background = new(new DrawColor(.1f, .2f, .3f)),
                   Border = new(new DrawColor(.2f, .3f, .4f), 2),
                   PaintAspects = [new AccentPaintAspect(new(1, 0, 0), new(1, 1, 0))],
                   Interaction = new("activate")
               }))
        {
        }
    }
}

internal sealed class FixedTextMeasurer : ITextMeasurer
{
    public TextSize Measure(string text, TextStyle style) => new(text.Length * style.Size / 2, style.Size);
}

internal sealed class AccentBorderRenderer : ElementAspectRenderer
{
    public override IReadOnlyList<DrawCommand> CreateUnderlayCommands(ArrangedElement element) =>
        element.Options.PaintAspects.OfType<AccentPaintAspect>()
            .Select(aspect => (DrawCommand)new RoundedRectangleCommand(element.Bounds, 0, aspect.UnderlayColor))
            .ToArray();

    public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element) =>
        element.Id == "item"
            ? [new RoundedBorderCommand(element.Bounds, 0, 2, new(0, 1, 1))]
            : base.CreateBorderCommands(element);

    public override IReadOnlyList<DrawCommand> CreateOverlayCommands(ArrangedElement element) =>
        element.Options.PaintAspects.OfType<AccentPaintAspect>()
            .Select(aspect => (DrawCommand)new RoundedBorderCommand(element.Bounds, 0, 1, aspect.OverlayColor))
            .ToArray();
}

internal sealed record AccentPaintAspect(DrawColor UnderlayColor, DrawColor OverlayColor) : IElementPaintAspect;