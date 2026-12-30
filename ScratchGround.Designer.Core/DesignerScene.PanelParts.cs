using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Shell;

namespace ScratchGround.Designer;

// The rows the panels are built from: sections, notes, rows of buttons, named fields, and lists.
internal sealed partial class DesignerScene
{
    private const float FieldLabelWidth = 82;

    // A section's name above its rows. Sections in a panel all look the same.
    private void DescribeSection(UiBuilder ui, string id, string text)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row)
            {
                Width = ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Fixed(22),
                AlignY = ElementAlign.End
            }
        }))
        {
            DescribeHeading(ui, "lbl", text);
        }
    }

    // A line or two of explanation, wrapped to the panel.
    private void DescribeNote(UiBuilder ui, string id, string text)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
            Text = new ElementText(text, BodyStyle, Muted, Wrap: true)
        })) { }
    }

    private UiBuilder.ElementScope OpenButtonRow(UiBuilder ui, string id, float? height = null) => ui.OpenElement(id, new ElementOptions
    {
        Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
        {
            Width = ElementSize.Grow with { Shrink = true },
            Height = ElementSize.Fixed(height ?? ControlHeight),
            AlignY = ElementAlign.Center
        }
    });

    // A row that starts with its name, in the same column as every other field's.
    private UiBuilder.ElementScope OpenFieldRow(UiBuilder ui, string id, string label, float? height = null)
    {
        UiBuilder.ElementScope row = OpenButtonRow(ui, id, height);
        using (ui.OpenElement("lbl", new ElementOptions
        {
            Layout = new ElementLayout { Width = ElementSize.Fixed(FieldLabelWidth), Height = ElementSize.Fit },
            Text = new ElementText(label, BodyStyle, Muted)
        })) { }

        return row;
    }

    // Two fields that belong together (a minimum and a maximum) share a row.
    private void DescribeFieldPair(UiBuilder ui, string id, string label, string firstEditorId, string secondEditorId)
    {
        using (OpenFieldRow(ui, id, label))
        {
            DescribeField(ui, "first", firstEditorId);
            DescribeField(ui, "second", secondEditorId);
        }
    }

    // A colour's field ends with the colour itself.
    private void DescribeColorRow(UiBuilder ui, string id, string label, string editorId, DrawColor color)
    {
        using (OpenFieldRow(ui, id, label))
        {
            DescribeField(ui, "inp", editorId);
            using (ui.OpenElement("swatch", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(ControlHeight), Height = ElementSize.Grow },
                Background = new ElementBackground(color, 4),
                Border = new ElementBorder(ControlBorder, 1, 4)
            })) { }
        }
    }

    private void DescribeField(UiBuilder ui, string id, string editorId, float? width = null)
    {
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 4)
            {
                Width = width is { } wide ? ElementSize.Fixed(wide) : ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Grow
            },
            Background = new ElementBackground(InputSurface, 4),
            Border = new ElementBorder(editing.FocusedEditorId == editorId ? AccentBorder : ControlBorder, 1, 4),
            EditableText = editing.Snapshot(editorId),
            Interaction = new ElementInteraction($"{DesignerEditing.ActionPrefix}{editorId}", 4)
        })) { }
    }

    // A row of a list: an icon where kinds differ, the name, and a quieter detail at the end.
    private void DescribeListRow(
        UiBuilder ui,
        string id,
        string text,
        string action,
        bool selected = false,
        string? detail = null,
        DesignerIcon? icon = null,
        DrawColor? fill = null,
        string? name = null)
    {
        DrawColor? background = selected ? AccentFill : fill;
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: RowTextInset, Gap: 6)
            {
                Width = ElementSize.Grow with { Shrink = true },
                Height = ElementSize.Fixed(ControlHeight),
                AlignY = ElementAlign.Center
            },
            Background = background is { } surface ? new ElementBackground(surface, 4) : null,
            Border = selected ? new ElementBorder(AccentBorder, 1, 4) : null,
            Interaction = new ElementInteraction(action, 4),
            PaintAspects = [name is null ? TextButtonName : new DesignerButtonName(name)]
        }))
        {
            DrawColor ink = background is { } filled ? theme.On(filled) : Foreground;
            if (icon is { } shown)
            {
                DescribeIconSlot(ui, shown, ink);
            }

            using (ui.OpenElement("lbl", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true }, Height = ElementSize.Fit },
                Text = new ElementText(text, SmallStyle, ink)
            })) { }

            // A long name and a long detail both shorten, the longer one first.
            if (!string.IsNullOrEmpty(detail))
            {
                using (ui.OpenElement("gap", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fixed(1) }
                })) { }

                using (ui.OpenElement("detail", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText(detail, CaptionStyle, background is null ? Muted : ink)
                })) { }
            }
        }
    }

    private static string Count(int count, string one) => count == 1 ? $"1 {one}" : $"{count} {one}s";
}
