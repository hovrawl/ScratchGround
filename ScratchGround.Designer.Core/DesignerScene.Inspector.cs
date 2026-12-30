using ScratchGround;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Shell;

namespace ScratchGround.Designer;

// The Inspector: the selected element's options, or the artboard's when nothing is selected.
internal sealed partial class DesignerScene
{
    private void DescribeInspectorBody(UiBuilder ui)
    {
        SceneNode? selected = SceneDocumentMutations.FindNodeByPath(document, selectedNodePath);
        if (selected is null)
        {
            DescribeSection(ui, "insp-artboard", "ARTBOARD");
            DescribeFieldPair(ui, "row-artboard", "Size", "artboard-w", "artboard-h");
            DescribeEditorRow(ui, "row-abg", "Background", "artboard-bg");
            return;
        }

        DescribeEditorRow(ui, "row-id", "ID", "node-id");
        if (selected.Widget is { } widget)
        {
            DescribeWidgetReference(ui, "row-widget-edit", $"{widget.DeclaringType}.{widget.MethodName}", "btn-edit-w");
            DescribeWidgetArguments(ui, widget);
        }

        DescribeInspectorLayout(ui, selected);
        DescribeInspectorSize(ui, selected);
        DescribeInspectorLook(ui, selected);
        if (selected.Interaction is not null)
        {
            DescribeInspectorClick(ui, selected.Interaction);
        }

        DescribeSection(ui, "insp-repeat", "REPEAT");
        DescribeEditorRow(ui, "row-rep-col", "For each", "repeat-collection");
        if (selected.Repeat is not null)
        {
            DescribeEditorRow(ui, "row-rep-cnt", "Copies", "repeat-count");
        }

        if (selected.Widget is null)
        {
            DescribeSection(ui, "insp-reuse", "REUSE");
            DescribeIconButton(ui, "btn-make-widget", DesignerIcon.Widgets, "Save this element and what's in it as a widget you can add again",
                "widget-make", "Save as a widget", grow: true);
        }
    }

    // What this use of the widget says: its texts, and whatever else its method takes.
    private void DescribeWidgetArguments(UiBuilder ui, WidgetInvocationSpec widget)
    {
        if (widget.Arguments is not { Count: > 0 } arguments)
        {
            return;
        }

        DescribeSection(ui, "insp-widget-args", "IN THIS ONE");
        int i = 0;
        foreach (string name in arguments.Keys)
        {
            if (!name.StartsWith('$'))
            {
                // "cardHeading" reads as "Card heading".
                string label = string.Concat(name.Select((c, at) => at == 0 ? char.ToUpperInvariant(c).ToString() :
                    char.IsUpper(c) && !char.IsUpper(name[at - 1]) ? " " + char.ToLowerInvariant(c) : c.ToString()));
                DescribeEditorRow(ui, $"row-warg-{i++}", label, WidgetArgumentPrefix + name);
            }
        }
    }

    // The widget an element comes from, with the way in to edit it.
    private void DescribeWidgetReference(UiBuilder ui, string id, string widget, string buttonId)
    {
        using (OpenButtonRow(ui, id))
        {
            using (ui.OpenElement("lbl", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                Text = new ElementText(widget, MonoStyle, Foreground)
            })) { }

            DescribeIconButton(ui, buttonId, DesignerIcon.ArrowRight, "Edit inside this widget", "widget-edit-selected", "Edit inside",
                fill: AccentFill);
        }
    }

    private void DescribeInspectorLayout(UiBuilder ui, SceneNode selected)
    {
        DescribeSection(ui, "insp-layout", "LAYOUT");
        bool row = selected.Layout.Direction == ElementDirection.Row;
        using (OpenFieldRow(ui, "row-dir", "Direction"))
        {
            DescribeIconButton(ui, "btn-dir", row ? DesignerIcon.ArrowRight : DesignerIcon.ArrowDown,
                row ? "Children in a row. Press for a column" : "Children in a column. Press for a row", "prop-toggle-dir",
                row ? "Row" : "Column", grow: true);
        }

        using (OpenFieldRow(ui, "row-align", "Align"))
        {
            DescribeSmallButton(ui, "btn-ax", AlignName(selected.Layout.AlignX, "Left", "Centre", "Right"), "prop-cycle-alignx", 90,
                name: "Where children sit across");
            DescribeSmallButton(ui, "btn-ay", AlignName(selected.Layout.AlignY, "Top", "Middle", "Bottom"), "prop-cycle-aligny", 90,
                name: "Where children sit up and down");
        }

        DescribeEditorRow(ui, "row-gap", "Gap", "gap");
        using (OpenFieldRow(ui, "row-pad", "Padding"))
        {
            if (selected.Layout.Sides is null)
            {
                DescribeField(ui, "inp", "padding");
            }

            DescribeToggleButton(ui, "tog-sides", "Each side", "prop-toggle-sides", selected.Layout.Sides is not null, 90,
                name: "Set the padding of each side on its own");
        }

        if (selected.Layout.Sides is not null)
        {
            DescribeFieldPair(ui, "row-pad-x", "Left, right", "pad-left", "pad-right");
            DescribeFieldPair(ui, "row-pad-y", "Top, bottom", "pad-top", "pad-bottom");
        }
    }

    private static string AlignName(ElementAlign align, string start, string center, string end) => align switch
    {
        ElementAlign.Start => start,
        ElementAlign.Center => center,
        _ => end
    };

    private void DescribeInspectorSize(UiBuilder ui, SceneNode selected)
    {
        DescribeSection(ui, "insp-size", "SIZE");
        DescribeSizeRows(ui, "w", "Width", selected.Layout.Width.Mode, "width");
        DescribeSizeRows(ui, "h", "Height", selected.Layout.Height.Mode, "height");
        DescribeEditorRow(ui, "row-aspect", "Aspect", "aspect-ratio");
        DescribeToggleButton(ui, "tog-shrink", "Shrink when tight", "prop-toggle-wshrink", selected.Layout.Width.Shrink, 90,
            name: "Get narrower when its row runs out of room");
    }

    // How a side is sized, its value when it has one, and its limits.
    private void DescribeSizeRows(UiBuilder ui, string id, string label, ElementSizeMode sizing, string editor)
    {
        using (OpenFieldRow(ui, $"row-{id}", label))
        {
            DescribeSmallButton(ui, $"btn-{id}", sizing.ToString(), $"prop-cycle-{id}", 90,
                name: $"{label}: fit, grow, fixed or percent");
            if (sizing is ElementSizeMode.Fixed or ElementSizeMode.Percent)
            {
                DescribeField(ui, "inp", $"{editor}-val");
            }
        }

        if (sizing != ElementSizeMode.Fixed)
        {
            DescribeFieldPair(ui, $"row-{id}-limits", "Min, max", $"{editor}-min", $"{editor}-max");
        }
    }

    private void DescribeInspectorLook(UiBuilder ui, SceneNode selected)
    {
        DescribeSection(ui, "insp-look", "LOOK AND CONTENT");
        using (OpenButtonRow(ui, "row-aspect-toggles"))
        {
            DescribeToggleButton(ui, "tog-bg", "Fill", "prop-toggle-bg", selected.Background is not null, 64);
            DescribeToggleButton(ui, "tog-bd", "Border", "prop-toggle-border", selected.Border is not null, 68);
            DescribeToggleButton(ui, PaintedButtonId, "Painted", "painted-toggle", selected.Painted is not null, 68,
                name: "One of your pieces, drawn behind it");
        }

        using (OpenButtonRow(ui, "row-extended-aspects"))
        {
            DescribeToggleButton(ui, "tog-tx", "Text", "prop-toggle-text", selected.Text is not null, 64);
            DescribeToggleButton(ui, "tog-in", "Click", "prop-toggle-interaction", selected.Interaction is not null, 68,
                name: "Sends an action when it's clicked");
            DescribeToggleButton(ui, "tog-ed", "Input", "prop-toggle-editable", selected.EditableText is not null, 58,
                name: "Text a person can edit");
            DescribeToggleButton(ui, "tog-img", "Image", "prop-toggle-image", selected.Image is not null, 58);
        }

        if (selected.Background is { } background)
        {
            DescribeColorRow(ui, "row-bgc", "Fill colour", "bg-color", background.Color.ToDrawColor());
            DescribeEditorRow(ui, "row-bgr", "Fill corner", "bg-radius");
        }

        if (selected.Border is { } border)
        {
            DescribeColorRow(ui, "row-bdc", "Border colour", "border-color", border.Color.ToDrawColor());
            DescribeEditorRow(ui, "row-bdw", "Border width", "border-width");
            DescribeEditorRow(ui, "row-bdr", "Border corner", "border-radius");
        }

        if (selected.Painted is { } painted)
        {
            DescribeInspectorPainted(ui, painted);
        }

        if (selected.Text is { } text)
        {
            DescribeEditorRow(ui, "row-tx", "Text", "text-content");
            DescribeEditorRow(ui, "row-txb", "From property", "text-binding");
            DescribeEditorRow(ui, "row-tf", "Font", "text-font");
            DescribeFieldPair(ui, "row-ts", "Size, weight", "text-size", "text-weight");
            DescribeColorRow(ui, "row-tc", "Text colour", "text-color", text.Color.ToDrawColor());
            DescribeToggleButton(ui, "tog-wrap", "Wrap lines", "prop-toggle-wrap", text.Wrap, 96);
        }

        using (OpenButtonRow(ui, "row-state-styles"))
        {
            DescribeIconButton(ui, "btn-hov", DesignerIcon.Plus, "Add a hover style", "prop-add-hover", "Hover", grow: true);
            DescribeIconButton(ui, "btn-prs", DesignerIcon.Plus, "Add a pressed style", "prop-add-press", "Pressed", grow: true);
        }
    }

    // What the element sends when it's clicked: typed in, or picked from the actions the search finds.
    private void DescribeInspectorClick(UiBuilder ui, InteractionSpec interaction)
    {
        DescribeSection(ui, "insp-click", "CLICK");
        DescribeEditorRow(ui, "row-act", "Action", "action");
        DescribeEditorRow(ui, "row-ar", "Click corner", "action-radius");
        using (OpenFieldRow(ui, "row-act-search", "Find action"))
        {
            DescribeField(ui, "inp", "action-search");
            DescribeIconButton(ui, "btn-act-quick", DesignerIcon.Plus, "Make a new action with this name", "action-quick-create", fill: AccentFill);
        }

        // The search narrows these, so only the first few show.
        IReadOnlyList<ActionDefinitionSpec> found = SearchAvailableActions(actionSearchQuery);
        for (int i = 0; i < found.Count && i < 4; i++)
        {
            ActionDefinitionSpec act = found[i];
            bool current = string.Equals(interaction.Action, act.ActionKey, StringComparison.Ordinal) ||
                           string.Equals(interaction.Action, act.Name, StringComparison.Ordinal);
            DescribeListRow(ui, $"act-pick-{i}", act.Name, $"assign-action:{act.ActionKey}", current, act.ActionKey);
        }

        if (found.Count > 4)
        {
            DescribeNote(ui, "act-pick-more", $"{found.Count - 4} more. Type to narrow them down.");
        }

        if (FindActionDefinition(interaction.Action) is { } assigned)
        {
            for (int i = 0; i < assigned.EffectiveArguments.Count; i++)
            {
                ActionArgumentSpec argument = assigned.EffectiveArguments[i];
                DescribeEditorRow(ui, $"row-abind-{i}", argument.Name, $"action-bind:{argument.Name}");
            }
        }
    }
}
