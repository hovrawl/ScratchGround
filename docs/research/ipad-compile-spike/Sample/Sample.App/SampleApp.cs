using IpadCompile;
using ScratchGround;
using ScratchGround.Kit;

namespace Sample;

/// <summary>A small app to compile on the iPad: two projects, a source generator, the Kit's controls and some state.</summary>
public sealed class SampleApp : PreviewApp
{
    private readonly KitPointer pointer = new(touchFirst: true);
    private List<Errand> errands = Errands.First();

    public override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
    {
        KitTheme theme = KitThemes.Resolve(KitThemePreference.System, ui.Appearance);
        using (ui.OpenElement("page", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 12)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                   },
                   Background = new ElementBackground(theme.Window),
               }))
        {
            KitText.Label(ui, "title", "Errands from a cloud agent", theme.Type.Title, theme.Foreground);
            KitText.Paragraph(ui, "about", Summary(), theme.Type.Body, theme.Muted);
            using (ui.OpenElement("list", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 6, Gap: 2) { Width = ElementSize.Grow },
                       Background = new ElementBackground(theme.Card, theme.Radius),
                   }))
            {
                for (int index = 0; index < errands.Count; index++)
                {
                    Errand errand = errands[index];
                    KitListRow.Describe(ui, $"errand-{index}", errand.Name, errand.Place, $"toggle:{index}", theme, pointer,
                        showCheck: errand.Done, selected: errand.Done);
                }
            }

            KitButtons.Describe(ui, "clear", new KitButton("clear") { Label = "Start again", Kind = KitButtonKind.Danger }, theme, pointer);
        }
    }

    private string Summary() => $"{errands.Count(errand => errand.Done)} of {errands.Count} done";

    public override void OnActivate(ArrangedElement element)
    {
        string action = element.Options.Interaction?.Action ?? "";
        if (action == "clear")
        {
            errands = Errands.First();
        }
        else if (action.StartsWith("toggle:"))
        {
            int index = int.Parse(action.AsSpan(7));
            errands[index] = errands[index] with { Done = !errands[index].Done };
        }
    }

    public override bool OnInput(UiInputEvent input) => pointer.Update(input);
    public override string SaveState() => Errands.Write(errands);
    public override void RestoreState(string state) => errands = Errands.Read(state);
}
