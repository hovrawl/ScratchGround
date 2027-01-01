namespace ScratchGround.Kit;

/// <summary>One row of a <see cref="KitPalette"/>: what it says, and what it stands for.</summary>
/// <param name="Text">What the row says, and what the query is matched against.</param>
/// <param name="Id">What the row stands for: a command's id, a file's path. It also names the row in
/// <see cref="KitPalette.Recent"/>.</param>
public sealed record KitPaletteItem(string Text, string Id)
{
    /// <summary>Muted words after the text, such as a file's folder; null for none.</summary>
    public string? Detail { get; init; }

    /// <summary>The keys that run it, shown at the row's end, such as "Ctrl+S"; null for none.</summary>
    public string? Keys { get; init; }

    /// <summary>An icon before the text; null for none.</summary>
    public KitIconShape? Icon { get; init; }

    /// <summary>True for a title over the rows under it, which is never chosen.</summary>
    public bool Heading { get; init; }

    /// <summary>Anything the app wants back with the choice; the palette never reads it.</summary>
    public object? Tag { get; init; }
}

/// <summary>
/// What a <see cref="KitPalette"/> lists for a query that starts with <paramref name="Prefix"/>, as an editor's box
/// has "&gt;" for commands and ":" for a line.
/// </summary>
/// <param name="Prefix">What the query starts with for this mode; an empty string for the mode with none.</param>
/// <param name="Placeholder">What the empty box says.</param>
/// <param name="Find">The rows for the query after the prefix, best first. <see cref="KitPalette.Filter"/> ranks a fixed
/// list.</param>
public sealed record KitPaletteMode(string Prefix, string Placeholder,
    Func<string, IReadOnlyList<KitPaletteItem>> Find);

/// <summary>
/// The box over the top of the window that quick choices go through: a query field, the rows its mode finds, a
/// selection moved with the arrow keys, Enter or a press to choose, and Escape or a press outside to close.
/// </summary>
/// <remarks>
/// <para>Passenger Scratch's quick pick (with "&gt;" and ":" modes), the Dock's palette and Starling's command list
/// were three versions of this. What the rows are and what a choice does stay with the app: give it modes, open it,
/// pass every input to <see cref="Update"/> first while <see cref="IsOpen"/>, and read <see cref="Chosen"/> when it
/// returns. Set <see cref="Layout"/> to the host's text layout, and turn on caret blinks while it is open.</para>
/// <para><see cref="Recent"/> holds the ids of the last rows chosen, newest first, so <see cref="Filter"/> puts them
/// first; the app can save and restore it.</para>
/// </remarks>
public sealed class KitPalette
{
    /// <summary>The id of the palette's card element.</summary>
    public const string CardId = "kit-palette";

    private const string FieldId = "kit-palette-query";
    private const string RowAction = "kit-palette-row:";
    private const int MostRecent = 8;
    private readonly KitFields fields = new();
    private readonly List<string> recent = [];
    private readonly IReadOnlyList<KitPaletteMode> modes;
    private IReadOnlyList<KitPaletteItem> rows = [];
    private string filledFor = "\0";
    private int top;
    private int selected = -1;

    /// <summary>Creates a palette with its modes.</summary>
    /// <param name="modes">The modes, matched by prefix, longest first; one with an empty prefix catches the rest.</param>
    public KitPalette(params IReadOnlyList<KitPaletteMode> modes)
    {
        ArgumentNullException.ThrowIfNull(modes);
        if (modes.Count == 0)
        {
            throw new ArgumentException("A palette needs at least one mode.", nameof(modes));
        }

        this.modes = modes.OrderByDescending(mode => mode.Prefix.Length).ToArray();
    }

    /// <summary>The host's text layout, for the query field.</summary>
    public ITextEditorLayout? Layout
    {
        get => fields.Layout;
        set => fields.Layout = value;
    }

    /// <summary>The most rows shown at once; more scroll with the selection.</summary>
    public int VisibleRows { get; init; } = 12;

    /// <summary>The card's width in DIPs (less on a narrow window).</summary>
    public float Width { get; init; } = 620;

    /// <summary>True while the palette shows.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The query as typed, prefix included.</summary>
    public string Query => fields.Text(FieldId);

    /// <summary>The rows for the query as it stands.</summary>
    public IReadOnlyList<KitPaletteItem> Rows
    {
        get
        {
            Fill();
            return rows;
        }
    }

    /// <summary>The index of the selected row, or -1 when there is none.</summary>
    public int Selected
    {
        get
        {
            Fill();
            return selected;
        }
    }

    /// <summary>The row chosen at the last <see cref="Update"/>, with the mode it came from; null otherwise.</summary>
    public (KitPaletteItem Item, KitPaletteMode Mode)? Chosen { get; private set; }

    /// <summary>The ids of the rows chosen last, newest first.</summary>
    public IReadOnlyList<string> Recent => recent;

    /// <summary>The mode for the query as it stands.</summary>
    public KitPaletteMode Mode => ModeFor(Query);

    /// <summary>Puts back saved recent ids, newest first.</summary>
    public void RestoreRecent(IEnumerable<string> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        recent.Clear();
        recent.AddRange(ids.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).Take(MostRecent));
    }

    /// <summary>Opens the palette with a starting query, such as "&gt;" for commands, the caret after it.</summary>
    /// <param name="query">The starting query.</param>
    /// <param name="style">The query's text style.</param>
    public void Open(string query, TextStyle style)
    {
        ArgumentNullException.ThrowIfNull(query);
        TextEditor editor = fields.Add(FieldId, query, style);
        editor.Select(query.Length, 0);
        fields.Focus(FieldId, selectAll: false);
        IsOpen = true;
        Chosen = null;
        filledFor = "\0";
    }

    /// <summary>Closes the palette; returns true when it was open.</summary>
    public bool Close()
    {
        bool was = IsOpen;
        IsOpen = false;
        fields.Blur();
        rows = [];
        selected = -1;
        return was;
    }

    /// <summary>Finds the rows again for the same query, as when an app's search finishes later. The selection stays
    /// on the same row where it can.</summary>
    public void Refresh()
    {
        string? id = selected >= 0 && selected < rows.Count ? rows[selected].Id : null;
        filledFor = "\0";
        Fill();
        int again = id is null ? -1 : IndexOf(id);
        if (again >= 0)
        {
            Select(again);
        }
    }

    /// <summary>
    /// Handles input while the palette is open: arrows, Page Up and Page Down move the selection, Enter or a press on a
    /// row chooses it, Escape or a press outside closes, and the rest goes to the query. Returns true while it is open
    /// (it takes all input) and on the event that closes it.
    /// </summary>
    public bool Update(in UiInputEvent input)
    {
        Chosen = null;
        if (!IsOpen)
        {
            return false;
        }

        Fill();
        switch (input.Kind)
        {
            case UiInputKind.KeyDown when input.Key == UiKey.Escape:
                Close();
                return true;
            case UiInputKind.KeyDown when input.Key == UiKey.Enter:
                Choose(selected);
                return true;
            case UiInputKind.KeyDown when input.Key is UiKey.Up or UiKey.Down or UiKey.PageUp or UiKey.PageDown:
                int step = input.Key switch
                {
                    UiKey.Up => -1,
                    UiKey.Down => 1,
                    UiKey.PageUp => -VisibleRows,
                    _ => VisibleRows,
                };
                Move(step);
                return true;
            case UiInputKind.PointerDown:
                if (KitPointer.ActionAt(input) is { } action && action.StartsWith(RowAction, StringComparison.Ordinal) &&
                    int.TryParse(action.AsSpan(RowAction.Length), out int index))
                {
                    Choose(index);
                    return true;
                }

                if (!InsideCard(input))
                {
                    Close();
                    return true;
                }

                // Only a press on the query reaches the field; anywhere else in the card it keeps its focus.
                if (KitPointer.ActionAt(input) is { } pressed && pressed.StartsWith(KitFields.ActionPrefix, StringComparison.Ordinal))
                {
                    fields.Update(input);
                }

                return true;
            case UiInputKind.PointerWheel when input.WheelDelta != 0:
                top = Math.Clamp(top - Math.Sign(input.WheelDelta) * 3, 0, Math.Max(0, rows.Count - VisibleRows));
                return true;
            case UiInputKind.FocusLost:
                return true;
        }

        fields.Update(input);
        Fill();
        return true;
    }

    /// <summary>Describes the palette over the top of the window; nothing while it is closed.</summary>
    /// <param name="ui">The builder to describe into, last in the scene.</param>
    /// <param name="theme">The theme to draw it in.</param>
    /// <param name="pointer">The hover state for its rows; null for none.</param>
    public void Describe(UiBuilder ui, KitTheme theme, KitPointer? pointer = null)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(theme);
        if (!IsOpen)
        {
            return;
        }

        Fill();
        UiViewport view = ui.Viewport;
        float width = view.IsKnown ? MathF.Min(Width, MathF.Max(200, view.Width - 32)) : Width;
        float x = view.IsKnown ? view.Width / 2 : width / 2 + 16;
        bool touch = pointer?.IsTouch == true;
        float rowHeight = theme.ControlHeightFor(touch);
        DrawColor paletteEdge = theme.SubtleBorder.A > 0 ? theme.SubtleBorder : theme.ControlBorder;
        using (ui.OpenElement(CardId, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Padding: 6, Gap: 4) { Width = ElementSize.Fixed(width) },
                   Background = new ElementBackground(theme.Card, theme.Radius),
                   Shadow = new ElementShadow(0, 14, 34, theme.Shadow),
                   Border = theme.HighlightEdge.A > 0
                       ? ElementBorder.FromBrush(DrawBrush.Vertical(theme.HighlightEdge, paletteEdge), 1, theme.Radius)
                       : new ElementBorder(paletteEdge, 1, theme.Radius),
                   Interaction = new ElementInteraction(CardId, theme.Radius),
                   Semantics = new ElementSemantics(UiRole.Dialog),
                   Floating = new ElementFloating(FloatingAttach.Root, ElementAnchor.CenterTop, ElementAnchor.LeftTop, x, 46,
                       ZIndex: 115),
               }))
        {
            using (ui.OpenElement("query", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row) { Width = ElementSize.Grow },
                   }))
            {
                fields.Describe(ui, FieldId, theme, touch);
                if (Query.Length == 0)
                {
                    using (ui.OpenElement("placeholder", new ElementOptions
                           {
                               Layout = new ElementLayout { Sides = new ElementPadding(8, 0, 8, 0), Height = ElementSize.Fixed(rowHeight), AlignY = ElementAlign.Center },
                               Text = new ElementText(Mode.Placeholder, theme.Type.Body, theme.Muted),
                               Floating = new ElementFloating(FloatingAttach.Parent, CapturesPointer: false),
                           }))
                    {
                    }
                }
            }

            if (rows.Count == 0)
            {
                KitText.Label(ui, "empty", "No matches", theme.Type.Body, theme.Muted);
                return;
            }

            int end = Math.Min(rows.Count, top + VisibleRows);
            for (int index = top; index < end; index++)
            {
                DescribeRow(ui, theme, pointer, index, rowHeight);
            }
        }
    }

    /// <summary>
    /// Ranks items against a query: every character of the query must appear in order (case ignored), runs and word
    /// starts score higher, and recent ids come first among equals. An empty query keeps the order, recent items first.
    /// </summary>
    /// <param name="items">The items to rank.</param>
    /// <param name="query">What was typed, without the mode's prefix.</param>
    /// <param name="recentIds">Ids to put first, newest first; null for none.</param>
    /// <returns>The matching items, best first.</returns>
    public static IReadOnlyList<KitPaletteItem> Filter(IEnumerable<KitPaletteItem> items, string query,
        IReadOnlyList<string>? recentIds = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);
        string trimmed = query.Trim();
        var ranked = new List<(KitPaletteItem Item, int Score, int Recent, int Order)>();
        int order = 0;
        foreach (KitPaletteItem item in items)
        {
            if (item.Heading)
            {
                continue;
            }

            int score = trimmed.Length == 0 ? 0 : Score(item.Text, trimmed);
            if (score < 0)
            {
                order++;
                continue;
            }

            int recentIndex = recentIds is null ? -1 : IndexOfOrdinal(recentIds, item.Id);
            ranked.Add((item, score, recentIndex < 0 ? int.MaxValue : recentIndex, order++));
        }

        return ranked
            .OrderByDescending(entry => entry.Score)
            .ThenBy(entry => entry.Recent)
            .ThenBy(entry => entry.Order)
            .Select(entry => entry.Item)
            .ToArray();
    }

    /// <summary>How well a query matches a text, or -1 when it doesn't: every query character in order, case
    /// ignored.</summary>
    public static int Score(string text, string query)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(query);
        int score = 0;
        int at = 0;
        int run = 0;
        foreach (char wanted in query)
        {
            if (char.IsWhiteSpace(wanted))
            {
                run = 0;
                continue;
            }

            int found = -1;
            for (int index = at; index < text.Length; index++)
            {
                if (char.ToLowerInvariant(text[index]) == char.ToLowerInvariant(wanted))
                {
                    found = index;
                    break;
                }
            }

            if (found < 0)
            {
                return -1;
            }

            bool wordStart = found == 0 || !char.IsLetterOrDigit(text[found - 1]) ||
                char.IsUpper(text[found]) && char.IsLower(text[found - 1]);
            run = found == at && at > 0 ? run + 1 : 0;
            score += 1 + run * 4 + (wordStart ? 6 : 0) + (found == 0 ? 4 : 0);
            at = found + 1;
        }

        // Shorter texts win among equal matches.
        return score * 100 - Math.Min(99, text.Length);
    }

    private void DescribeRow(UiBuilder ui, KitTheme theme, KitPointer? pointer, int index, float height)
    {
        KitPaletteItem item = rows[index];
        string action = RowAction + index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        bool isSelected = index == selected;
        DrawColor? layer = !item.Heading && !isSelected ? pointer?.LayerFor(action, theme) : null;
        using (ui.OpenElement("row-" + index, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(item.Heading ? height * 0.8f : height),
                       Sides = new ElementPadding(8, 0, 8, 0),
                       AlignY = ElementAlign.Center,
                   },
                   Background = isSelected ? new ElementBackground(theme.Selection, theme.ControlRadius) : null,
                   Interaction = item.Heading ? null : new ElementInteraction(action, theme.ControlRadius),
                   Semantics = new ElementSemantics(item.Heading ? UiRole.Heading : UiRole.ListItem,
                       States: isSelected ? UiStates.Selected : UiStates.None),
                   PaintAspects = layer is { } color ? [new KitLayerAspect(color)] : [],
               }))
        {
            if (item.Heading)
            {
                KitText.Label(ui, "heading", item.Text, theme.Type.Caption, theme.Muted);
                return;
            }

            if (item.Icon is { } icon)
            {
                KitText.Icon(ui, "icon", icon, theme.Foreground);
            }

            KitText.Label(ui, "text", item.Text, theme.Type.Body, theme.Foreground);
            if (item.Detail is { Length: > 0 } detail)
            {
                using (ui.OpenElement("detail", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true } },
                           Text = new ElementText(detail, theme.Type.Caption, theme.Muted),
                       }))
                {
                }
            }
            else
            {
                KitText.Spacer(ui);
            }

            if (item.Keys is { Length: > 0 } keys)
            {
                KitText.Label(ui, "keys", keys, theme.Type.Caption, theme.Muted);
            }
        }
    }

    private KitPaletteMode ModeFor(string query)
    {
        foreach (KitPaletteMode mode in modes)
        {
            if (query.StartsWith(mode.Prefix, StringComparison.Ordinal))
            {
                return mode;
            }
        }

        return modes[^1];
    }

    private void Fill()
    {
        string query = Query;
        if (!IsOpen || query == filledFor)
        {
            return;
        }

        filledFor = query;
        KitPaletteMode mode = ModeFor(query);
        string rest = query.StartsWith(mode.Prefix, StringComparison.Ordinal) ? query[mode.Prefix.Length..] : query;
        rows = mode.Find(rest) ?? [];
        top = 0;
        selected = -1;
        Move(1);
    }

    private void Move(int step)
    {
        if (rows.Count == 0)
        {
            selected = -1;
            return;
        }

        int index = selected < 0 ? (step > 0 ? -1 : rows.Count) : selected;
        int direction = Math.Sign(step);
        int target = Math.Clamp(index + step, 0, rows.Count - 1);
        // Headings are skipped in the direction of travel, then the other way at either end.
        while (target >= 0 && target < rows.Count && rows[target].Heading)
        {
            target += direction;
        }

        if (target < 0 || target >= rows.Count)
        {
            target = Math.Clamp(index + step, 0, rows.Count - 1);
            while (target >= 0 && target < rows.Count && rows[target].Heading)
            {
                target -= direction;
            }
        }

        if (target >= 0 && target < rows.Count && !rows[target].Heading)
        {
            Select(target);
        }
    }

    private void Select(int index)
    {
        selected = index;
        if (index < top)
        {
            top = index;
        }
        else if (index >= top + VisibleRows)
        {
            top = index - VisibleRows + 1;
        }
    }

    private void Choose(int index)
    {
        if (index < 0 || index >= rows.Count || rows[index].Heading)
        {
            return;
        }

        KitPaletteItem item = rows[index];
        KitPaletteMode mode = Mode;
        recent.Remove(item.Id);
        recent.Insert(0, item.Id);
        if (recent.Count > MostRecent)
        {
            recent.RemoveAt(recent.Count - 1);
        }

        Close();
        Chosen = (item, mode);
    }

    private int IndexOf(string id)
    {
        for (int index = 0; index < rows.Count; index++)
        {
            if (rows[index].Id == id && !rows[index].Heading)
            {
                return index;
            }
        }

        return -1;
    }

    private static int IndexOfOrdinal(IReadOnlyList<string> list, string value)
    {
        for (int index = 0; index < list.Count; index++)
        {
            if (string.Equals(list[index], value, StringComparison.Ordinal))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool InsideCard(in UiInputEvent input)
    {
        if (input.ElementPath is not { } path || input.PresentedFrame is not { } frame)
        {
            return false;
        }

        foreach (ArrangedElement element in frame.Elements)
        {
            if (element.Id == CardId)
            {
                return path == element.Path || path.StartsWith(element.Path + "/", StringComparison.Ordinal);
            }
        }

        return false;
    }
}
