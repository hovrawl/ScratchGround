using ScratchGround;

if (typeof(ClayLayoutAdapter).Assembly.GetName().Name != "ScratchGround.Ui")
{
    throw new InvalidOperationException("The layout API did not come from the extracted library assembly.");
}

if (typeof(ClayLayoutAdapter).Assembly.GetReferencedAssemblies().Any(assembly => assembly.Name == "ScratchGround"))
{
    throw new InvalidOperationException("The UI library must not depend on the application assembly.");
}

var renderer = new AccentBorderRenderer();
using var layout = new ClayLayoutAdapter(new FixedTextMeasurer(), renderer);
UiBuilder builder = new();
using (builder.OpenElement("target", new()
       {
           Layout = new() { Width = ElementSize.Fixed(40), Height = ElementSize.Fixed(30) },
           Background = new(new DrawColor(.1f, .2f, .3f)),
           Border = new(new DrawColor(.2f, .3f, .4f), 2),
           Interaction = new("activate")
       }))
{
}

ElementFrame arranged = layout.Arrange(builder.Complete(), 100, 80);
if (arranged.Commands.Count != arranged.CommandSources.Count ||
    arranged.Commands.OfType<RoundedBorderCommand>().Single().Color != new DrawColor(0, 1, 1))
{
    throw new InvalidOperationException("The custom aspect renderer or command provenance failed.");
}

ArrangedElement target = arranged.Elements.Single(element => element.Id == "target");
ElementFrame presented = ElementPresentation.TranslateSubtree(arranged, target.Path, 20, 10);
if (arranged.HitTest(10, 10)?.Id != "target" || presented.HitTest(30, 20)?.Id != "target" ||
    presented.HitTest(10, 10) is not null)
{
    throw new InvalidOperationException("Presented bounds and hit-testing are not aligned.");
}

ScalarTransition transition = new(0, 1, progress => progress * progress);
transition.Retarget(1, 0);
if (!transition.Advance(.5) || Math.Abs(transition.Value - .25f) > .001f)
{
    throw new InvalidOperationException("The caller-supplied easing function was not applied.");
}

Console.WriteLine("Library consumer checks passed.");

internal sealed class FixedTextMeasurer : ITextMeasurer
{
    public TextSize Measure(string text, TextStyle style) => new(text.Length * style.Size / 2, style.Size);
}

internal sealed class AccentBorderRenderer : ElementAspectRenderer
{
    public override IReadOnlyList<DrawCommand> CreateBorderCommands(ArrangedElement element) =>
        element.Id == "target"
            ? [new RoundedBorderCommand(element.Bounds, 0, 2, new(0, 1, 1))]
            : base.CreateBorderCommands(element);
}