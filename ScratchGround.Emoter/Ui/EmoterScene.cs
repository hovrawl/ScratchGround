using ScratchGround.Emoter.Data;
using ScratchGround.Emoter.Search;
using ScratchGround.Emoter.Storage;

namespace ScratchGround.Emoter.Ui;

internal enum EmoterCommandKind
{
    None,
    Insert,
    Copy,
    Dismiss
}

internal readonly record struct EmoterCommand(EmoterCommandKind Kind, string? Glyph = null)
{
    public static EmoterCommand None => default;
    public static EmoterCommand Dismiss => new(EmoterCommandKind.Dismiss);
    public static EmoterCommand Insert(string glyph) => new(EmoterCommandKind.Insert, glyph);
    public static EmoterCommand Copy(string glyph) => new(EmoterCommandKind.Copy, glyph);
}

internal sealed class EmoterScene
{
    public const float CardWidth = 360;
    public const float CardHeight = 344;
    public const float ShadowMargin = 32;
    public const float WindowWidth = CardWidth + ShadowMargin * 2;
    public const float WindowHeight = CardHeight + ShadowMargin * 2;
    public const int GridColumns = 8;
    public const int VisibleGridRows = 6;

    private const float CardCornerRadius = 12;
    private const float RootPadding = 12;
    private const float RootGap = 8;
    private const float SearchHeight = 34;
    private const float SectionHeaderHeight = 16;
    private const float CellWidth = 39;
    private const float CellHeight = 36;
    private const float CellGap = 2;
    private const float RowPitch = CellHeight + CellGap;
    private const float GridHeight = VisibleGridRows * CellHeight + (VisibleGridRows - 1) * CellGap;
    private const float ScrollbarWidth = 5;
    private const float FooterHeight = 20;

    private const string CardElementId = "emoter-card";
    private const string GridRowsElementId = "grid-rows";
    private const string SearchElementId = "search-input";
    private const string EmojiActionPrefix = "emoji:";

    private static readonly (float Spread, float OffsetY, float Alpha)[] ShadowLayers = CreateShadowLayers();

    private static readonly DrawColor SurfaceColor = new(0.09f, 0.10f, 0.13f);
    private static readonly DrawColor SurfaceBorderColor = new(0.24f, 0.27f, 0.34f);
    private static readonly DrawColor TextPrimary = new(0.94f, 0.95f, 0.98f);
    private static readonly DrawColor TextMuted = new(0.60f, 0.65f, 0.74f);
    private static readonly DrawColor AccentText = new(0.55f, 0.82f, 1.00f);
    private static readonly DrawColor CellSelectedBg = new(0.22f, 0.36f, 0.56f, 0.90f);
    private static readonly DrawColor CellSelectedBorder = new(0.48f, 0.74f, 1.00f);
    private static readonly DrawColor CellHoverBg = new(0.18f, 0.21f, 0.28f, 0.85f);
    private static readonly DrawColor ScrollbarTrackColor = new(0.14f, 0.16f, 0.20f);
    private static readonly DrawColor ScrollbarThumbColor = new(0.42f, 0.48f, 0.58f);

    private static readonly TextStyle SearchStyle = new("Segoe UI", 14);
    private static readonly TextStyle SectionStyle = new("Segoe UI", 11, 600);
    private static readonly TextStyle EmojiStyle = new("Segoe UI Emoji", 20);
    private static readonly TextStyle FooterNameStyle = new("Segoe UI", 12, 600);
    private static readonly TextStyle FooterHintStyle = new("Segoe UI", 11);
    private static readonly TextStyle EmptyStateStyle = new("Segoe UI", 13);

    private static readonly TextEditorAppearance SearchAppearance = new(
        TextColor: TextPrimary,
        BackgroundColor: new(0.06f, 0.07f, 0.09f),
        BorderColor: new(0.24f, 0.27f, 0.34f),
        FocusBorderColor: new(0.45f, 0.72f, 1.00f),
        SelectionColor: new(0.25f, 0.50f, 0.90f, 0.65f),
        CaretColor: TextPrimary,
        CornerRadius: 7,
        BorderWidth: 1,
        HorizontalInset: 10,
        VerticalInset: 7);

    private readonly EmojiCatalog catalog;
    private readonly RecentEmojiStore recents;
    private readonly ITextClipboard clipboard;
    private readonly EmojiGridViewport viewport = new(GridColumns, VisibleGridRows);
    private TextEditor searchEditor;
    private ITextEditorLayout? editorLayout;
    private List<EmojiMatch> matches = [];
    private int selectedIndex;
    private int hoveredIndex = -1;
    private bool caretVisible = true;
    private string? statusNotice;
    private EmoterCommand pendingCommand;
    private GridWindow lastWindow;

    public bool HasActiveAnimations => viewport.IsAnimating;

    public bool AdvanceAnimations(double deltaSeconds) =>
        viewport.Advance(deltaSeconds, matches.Count);

    public EmoterScene(
        EmojiCatalog? catalog = null,
        RecentEmojiStore? recents = null,
        ITextClipboard? clipboard = null)
    {
        this.catalog = catalog ?? EmojiCatalog.Default;
        this.recents = recents ?? new RecentEmojiStore();
        this.clipboard = clipboard ?? new WindowsTextClipboard();
        searchEditor = CreateSearchEditor();
        RefreshMatches();
    }

    public bool HasFocusedTextEditor => searchEditor.Focused;

    public string Query => searchEditor.Text;

    public IReadOnlyList<EmojiMatch> Matches => matches;

    public int SelectedIndex => selectedIndex;

    public EmojiEntry? SelectedEntry =>
        selectedIndex >= 0 && selectedIndex < matches.Count ? matches[selectedIndex].Entry : null;

    public EmojiGridViewport Viewport => viewport;

    public string? StatusNotice => statusNotice;

    public EmoterCommand TakePendingCommand()
    {
        EmoterCommand command = pendingCommand;
        pendingCommand = EmoterCommand.None;
        return command;
    }

    public void ResetForSummon()
    {
        searchEditor = CreateSearchEditor();
        searchEditor.SetFocused(true);
        if (editorLayout is not null)
        {
            searchEditor.SetBounds(DefaultSearchBounds(), editorLayout);
        }

        caretVisible = true;
        statusNotice = null;
        pendingCommand = EmoterCommand.None;
        hoveredIndex = -1;
        selectedIndex = 0;
        viewport.Reset();
        RefreshMatches();
    }

    public void OnDismissed()
    {
        searchEditor.SetFocused(false);
        searchEditor.ClearInteraction();
        hoveredIndex = -1;
        pendingCommand = EmoterCommand.None;
    }

    public void SetStatusNotice(string? message)
    {
        statusNotice = string.IsNullOrWhiteSpace(message) ? null : message;
    }

    public void SetEditorLayout(ITextEditorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        editorLayout = layout;
    }

    public IReadOnlyList<ElementDescription> Describe(ITextEditorLayout? layout = null)
    {
        if (layout is not null)
        {
            editorLayout = layout;
        }

        GridWindow window = viewport.ComputeWindow(matches.Count);
        lastWindow = window;
        UiBuilder ui = new();

        using (ui.OpenElement("emoter-root", new()
               {
                   Layout = new(ElementDirection.Column, Padding: ShadowMargin)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   }
               }))
        {
            using (ui.OpenElement(CardElementId, new()
                   {
                       Layout = new(ElementDirection.Column, Padding: RootPadding, Gap: RootGap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       },
                       Background = new(SurfaceColor, CardCornerRadius),
                       Border = new(SurfaceBorderColor, 1, CardCornerRadius)
                   }))
            {
                DescribeSearchInput(ui);
                DescribeSectionHeader(ui);
                DescribeGridArea(ui, window);
                DescribeFooter(ui);
            }
        }

        return ui.Complete();
    }

    public ElementFrame PresentFrame(ElementFrame arrangedFrame)
    {
        ArgumentNullException.ThrowIfNull(arrangedFrame);
        SyncSearchBounds(arrangedFrame);

        if (!TryFindElement(arrangedFrame, CardElementId, out ArrangedElement? card) || card is null)
        {
            return arrangedFrame;
        }

        bool hasSources = arrangedFrame.CommandSources.Count == arrangedFrame.Commands.Count;
        float scrollOffsetY = lastWindow.SubRowFraction > 0f ? -lastWindow.SubRowFraction * RowPitch : 0f;
        ArrangedElement? gridRows = scrollOffsetY != 0f && hasSources &&
            TryFindElement(arrangedFrame, GridRowsElementId, out ArrangedElement? foundGridRows)
                ? foundGridRows
                : null;
        string? gridRowsPath = gridRows?.Path;
        DrawRect gridBounds = gridRows?.Bounds ?? default;

        int shadowCount = ShadowLayers.Length;
        List<DrawCommand> commands = new(arrangedFrame.Commands.Count + shadowCount + (gridRows is not null ? 2 : 0));
        List<DrawCommandSource>? sources = hasSources
            ? new List<DrawCommandSource>(arrangedFrame.CommandSources.Count + shadowCount + (gridRows is not null ? 2 : 0))
            : null;

        DrawRect cardBounds = card.Bounds;
        for (int i = 0; i < shadowCount; i++)
        {
            (float spread, float offsetY, float alpha) = ShadowLayers[i];
            DrawRect shadowRect = new(
                cardBounds.X - spread,
                cardBounds.Y - spread + offsetY,
                cardBounds.Width + spread * 2f,
                cardBounds.Height + spread * 2f);
            commands.Add(new RoundedRectangleCommand(
                shadowRect,
                CardCornerRadius + spread * 0.75f,
                new DrawColor(0f, 0f, 0f, alpha)));
            sources?.Add(new DrawCommandSource(card.Path));
        }

        if (gridRowsPath is null)
        {
            commands.AddRange(arrangedFrame.Commands);
            sources?.AddRange(arrangedFrame.CommandSources);
            return sources is not null
                ? arrangedFrame with { Commands = commands.AsReadOnly(), CommandSources = sources.AsReadOnly() }
                : arrangedFrame with { Commands = commands.AsReadOnly() };
        }

        bool clipOpen = false;
        DrawCommandSource gridSource = new(gridRowsPath);
        for (int i = 0; i < arrangedFrame.Commands.Count; i++)
        {
            DrawCommand command = arrangedFrame.Commands[i];
            DrawCommandSource source = arrangedFrame.CommandSources[i];
            bool inGrid = IsDescendantPath(source.ElementPath, gridRowsPath);

            if (inGrid && !clipOpen)
            {
                commands.Add(new PushClipCommand(gridBounds));
                sources!.Add(gridSource);
                clipOpen = true;
            }
            else if (!inGrid && clipOpen)
            {
                commands.Add(new PopClipCommand());
                sources!.Add(gridSource);
                clipOpen = false;
            }

            commands.Add(inGrid ? OffsetCommandY(command, scrollOffsetY) : command);
            sources!.Add(source);
        }

        if (clipOpen)
        {
            commands.Add(new PopClipCommand());
            sources!.Add(gridSource);
        }

        var elements = new ArrangedElement[arrangedFrame.Elements.Count];
        for (int i = 0; i < arrangedFrame.Elements.Count; i++)
        {
            ArrangedElement element = arrangedFrame.Elements[i];
            if (IsDescendantPath(element.Path, gridRowsPath))
            {
                DrawRect shifted = new(element.Bounds.X, element.Bounds.Y + scrollOffsetY, element.Bounds.Width, element.Bounds.Height);
                elements[i] = element with { Bounds = IntersectRect(shifted, gridBounds) };
            }
            else
            {
                elements[i] = element;
            }
        }

        return arrangedFrame with
        {
            Commands = commands.AsReadOnly(),
            CommandSources = sources!.AsReadOnly(),
            Elements = Array.AsReadOnly(elements)
        };
    }

    private static (float Spread, float OffsetY, float Alpha)[] CreateShadowLayers()
    {
        const int count = 20;
        const float maxSpread = 22f;
        const float minSpread = 1f;
        const float maxOffsetY = 8f;
        const float minOffsetY = 1f;

        var layers = new (float Spread, float OffsetY, float Alpha)[count];
        for (int i = 0; i < count; i++)
        {
            float t = i / (float)(count - 1);
            float spread = maxSpread + (minSpread - maxSpread) * t;
            float offsetY = maxOffsetY + (minOffsetY - maxOffsetY) * t;
            float alpha = 0.0025f + 0.048f * t * t;
            layers[i] = (spread, offsetY, alpha);
        }

        return layers;
    }

    private static bool IsDescendantPath(string path, string ancestorPath) =>
        path.Length > ancestorPath.Length &&
        path.StartsWith(ancestorPath, StringComparison.Ordinal) &&
        path[ancestorPath.Length] == '/';

    private static DrawCommand OffsetCommandY(DrawCommand command, float dy) =>
        command switch
        {
            RoundedRectangleCommand rect => rect with { Bounds = OffsetRectY(rect.Bounds, dy) },
            RoundedBorderCommand border => border with { Bounds = OffsetRectY(border.Bounds, dy) },
            TextBoxCommand text => text with { Bounds = OffsetRectY(text.Bounds, dy) },
            PushClipCommand clip => clip with { Bounds = OffsetRectY(clip.Bounds, dy) },
            _ => command
        };

    private static DrawRect OffsetRectY(DrawRect rect, float dy) =>
        new(rect.X, rect.Y + dy, rect.Width, rect.Height);

    private static DrawRect IntersectRect(DrawRect a, DrawRect b)
    {
        float left = MathF.Max(a.X, b.X);
        float top = MathF.Max(a.Y, b.Y);
        float right = MathF.Min(a.Right, b.Right);
        float bottom = MathF.Min(a.Bottom, b.Bottom);
        return right > left && bottom > top
            ? new DrawRect(left, top, right - left, bottom - top)
            : new DrawRect(left, top, 0, 0);
    }

    public bool HandleInput(WindowsUiInputEvent input)
    {
        switch (input.Kind)
        {
            case WindowsUiInputKind.CaretBlink:
                if (!searchEditor.Focused)
                {
                    return false;
                }

                caretVisible = !caretVisible;
                return true;

            case WindowsUiInputKind.PointerMoved:
                return HandlePointerMoved(input);

            case WindowsUiInputKind.PointerLeft:
                if (hoveredIndex < 0)
                {
                    return false;
                }

                hoveredIndex = -1;
                return true;

            case WindowsUiInputKind.PointerDown:
                return HandlePointerDown(input);

            case WindowsUiInputKind.PointerUp:
                searchEditor.PointerUp();
                return false;

            case WindowsUiInputKind.PointerCaptureLost:
                searchEditor.ClearInteraction();
                return false;

            case WindowsUiInputKind.PointerWheel:
                return viewport.ScrollByWheel(input.WheelDelta, matches.Count);

            case WindowsUiInputKind.Character:
                return HandleCharacter(input);

            case WindowsUiInputKind.KeyDown:
                return HandleKeyDown(input);

            default:
                return false;
        }
    }

    public bool ActivateAction(string? action)
    {
        if (TryParseEmojiAction(action, out int index) && index >= 0 && index < matches.Count)
        {
            selectedIndex = index;
            pendingCommand = EmoterCommand.Insert(matches[index].Entry.Glyph);
            return true;
        }

        return false;
    }

    private void DescribeSearchInput(UiBuilder ui)
    {
        using (ui.OpenElement(SearchElementId, new()
               {
                   Layout = new()
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SearchHeight)
                   },
                   EditableText = searchEditor.Snapshot(caretVisible),
                   Interaction = new(SearchElementId),
                   Cursor = UiCursor.Text
               }))
        {
        }
    }

    private void DescribeSectionHeader(UiBuilder ui)
    {
        bool hasQuery = !string.IsNullOrWhiteSpace(searchEditor.Text);
        bool hasRecents = recents.Items.Count > 0;
        string leftLabel = hasQuery
            ? $"Results ({matches.Count})"
            : hasRecents ? "Recent & All Emojis" : "All Emojis";
        string rightLabel = hasQuery
            ? string.Empty
            : "Type to fuzzy search";

        using (ui.OpenElement("section-header", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(SectionHeaderHeight)
                   }
               }))
        {
            using (ui.OpenElement("section-title", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Text = new(leftLabel, SectionStyle, TextMuted, Wrap: false)
                   }))
            {
            }

            if (rightLabel.Length > 0)
            {
                using (ui.OpenElement("section-hint", new()
                       {
                           Layout = new() { Height = ElementSize.Grow },
                           Text = new(rightLabel, SectionStyle, TextMuted, Wrap: false)
                       }))
                {
                }
            }
        }
    }

    private void DescribeGridArea(UiBuilder ui, GridWindow window)
    {
        using (ui.OpenElement("grid-area", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 6)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(GridHeight)
                   }
               }))
        {
            using (ui.OpenElement(GridRowsElementId, new()
                   {
                       Layout = new(ElementDirection.Column, Gap: CellGap)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(GridHeight)
                       }
                   }))
            {
                if (matches.Count == 0)
                {
                    using (ui.OpenElement("empty-state", new()
                           {
                               Layout = new(ElementDirection.Row, Padding: 12)
                               {
                                   Width = ElementSize.Grow,
                                   Height = ElementSize.Fixed(GridHeight)
                               },
                               Text = new("No matching emojis", EmptyStateStyle, TextMuted, Wrap: false)
                           }))
                    {
                    }
                }
                else
                {
                    int rowsToRender = Math.Min(window.RenderRows, Math.Max(0, window.TotalRows - window.FirstRow));
                    for (int rowOffset = 0; rowOffset < rowsToRender; rowOffset++)
                    {
                        int rowIndex = window.FirstRow + rowOffset;
                        int rowStart = rowIndex * GridColumns;
                        int rowEnd = Math.Min(matches.Count, rowStart + GridColumns);

                        using (ui.OpenElement($"row-{rowIndex}", new()
                               {
                                   Layout = new(ElementDirection.Row, Gap: CellGap)
                                   {
                                       Width = ElementSize.Grow,
                                       Height = ElementSize.Fixed(CellHeight)
                                   }
                               }))
                        {
                            for (int itemIndex = rowStart; itemIndex < rowEnd; itemIndex++)
                            {
                                DescribeEmojiCell(ui, itemIndex, matches[itemIndex]);
                            }
                        }
                    }
                }
            }

            DescribeScrollbar(ui, window);
        }
    }

    private void DescribeEmojiCell(UiBuilder ui, int index, EmojiMatch match)
    {
        bool isSelected = index == selectedIndex;
        bool isHovered = index == hoveredIndex;

        ElementBackground? background = isSelected
            ? new(CellSelectedBg, 6)
            : isHovered ? new(CellHoverBg, 6) : null;
        ElementBorder? border = isSelected ? new(CellSelectedBorder, 1, 6) : null;

        using (ui.OpenElement($"cell-{index}", new()
               {
                   Layout = new(ElementDirection.Row, Padding: 5)
                   {
                       Width = ElementSize.Fixed(CellWidth),
                       Height = ElementSize.Fixed(CellHeight)
                   },
                   Background = background,
                   Border = border,
                   Text = new(match.Entry.Glyph, EmojiStyle, TextPrimary, Wrap: false, CacheBitmap: true),
                   Interaction = new($"{EmojiActionPrefix}{index}", Radius: 6),
                   Cursor = UiCursor.Pointer
               }))
        {
        }
    }

    private static void DescribeScrollbar(UiBuilder ui, GridWindow window)
    {
        float trackHeight = GridHeight;
        float thumbHeight = Math.Max(16f, trackHeight * window.ThumbHeightFraction);
        float thumbOffset = Math.Clamp(trackHeight * window.ThumbOffsetFraction, 0f, Math.Max(0f, trackHeight - thumbHeight));

        using (ui.OpenElement("scrollbar-track", new()
               {
                   Layout = new(ElementDirection.Column)
                   {
                       Width = ElementSize.Fixed(ScrollbarWidth),
                       Height = ElementSize.Fixed(trackHeight)
                   },
                   Background = new(ScrollbarTrackColor, 3)
               }))
        {
            if (thumbOffset > 0.5f)
            {
                using (ui.OpenElement("scrollbar-spacer", new()
                       {
                           Layout = new()
                           {
                               Width = ElementSize.Fixed(ScrollbarWidth),
                               Height = ElementSize.Fixed(thumbOffset)
                           }
                       }))
                {
                }
            }

            if (window.TotalRows > window.VisibleRows)
            {
                using (ui.OpenElement("scrollbar-thumb", new()
                       {
                           Layout = new()
                           {
                               Width = ElementSize.Fixed(ScrollbarWidth),
                               Height = ElementSize.Fixed(thumbHeight)
                           },
                           Background = new(ScrollbarThumbColor, 3)
                       }))
                {
                }
            }
        }
    }

    private void DescribeFooter(UiBuilder ui)
    {
        using (ui.OpenElement("footer", new()
               {
                   Layout = new(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(FooterHeight)
                   }
               }))
        {
            if (!string.IsNullOrEmpty(statusNotice))
            {
                using (ui.OpenElement("footer-status", new()
                       {
                           Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                           Text = new(statusNotice, FooterNameStyle, AccentText, Wrap: false)
                       }))
                {
                }

                return;
            }

            string selectedName = SelectedEntry?.Name ?? "No emoji selected";
            using (ui.OpenElement("footer-name", new()
                   {
                       Layout = new() { Width = ElementSize.Grow, Height = ElementSize.Grow },
                       Text = new(selectedName, FooterNameStyle, TextPrimary, Wrap: false)
                   }))
            {
            }

            using (ui.OpenElement("footer-hint", new()
                   {
                       Layout = new() { Height = ElementSize.Grow },
                       Text = new("Enter · Ctrl+C", FooterHintStyle, TextMuted, Wrap: false)
                   }))
            {
            }
        }
    }

    private bool HandlePointerMoved(WindowsUiInputEvent input)
    {
        bool changed = false;

        if (editorLayout is not null && TryGetSearchBounds(input.PresentedFrame, out DrawRect bounds))
        {
            searchEditor.SetBounds(bounds, editorLayout);
            LogicalPoint point = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);
            if (searchEditor.PointerMove(point.X, point.Y, editorLayout))
            {
                changed = true;
            }
        }

        int nextHovered = ResolveEmojiIndex(input.PresentedFrame, input.ElementPath);
        if (nextHovered != hoveredIndex)
        {
            hoveredIndex = nextHovered;
            changed = true;
        }

        return changed;
    }

    private bool HandlePointerDown(WindowsUiInputEvent input)
    {
        if (input.Button != WindowsUiPointerButton.Primary)
        {
            return false;
        }

        if (input.PresentedFrame is not null &&
            TryFindElement(input.PresentedFrame, CardElementId, out ArrangedElement? card) &&
            card is not null)
        {
            LogicalPoint clickPoint = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);
            DrawRect cardBounds = card.Bounds;
            bool insideCard = clickPoint.X >= cardBounds.X && clickPoint.X <= cardBounds.Right &&
                              clickPoint.Y >= cardBounds.Y && clickPoint.Y <= cardBounds.Bottom;
            if (!insideCard)
            {
                pendingCommand = EmoterCommand.Dismiss;
                return true;
            }
        }

        if (IsSearchElement(input.ElementPath) && editorLayout is not null &&
            TryGetSearchBounds(input.PresentedFrame, out DrawRect bounds))
        {
            searchEditor.SetFocused(true);
            caretVisible = true;
            searchEditor.SetBounds(bounds, editorLayout);
            LogicalPoint point = WindowsUiGeometry.ClientPixelsToDips(input.ClientX, input.ClientY, input.Dpi);
            searchEditor.PointerDown(point.X, point.Y, input.TimeSeconds, editorLayout);
            return true;
        }

        int index = ResolveEmojiIndex(input.PresentedFrame, input.ElementPath);
        if (index >= 0 && index < matches.Count)
        {
            selectedIndex = index;
            pendingCommand = EmoterCommand.Insert(matches[index].Entry.Glyph);
            return true;
        }

        return false;
    }

    private bool HandleCharacter(WindowsUiInputEvent input)
    {
        if (editorLayout is null)
        {
            return false;
        }

        SyncSearchBounds(input.PresentedFrame);
        searchEditor.SetFocused(true);
        string previous = searchEditor.Text;
        bool handled = searchEditor.Character(input.Character, editorLayout);
        if (!handled)
        {
            return false;
        }

        caretVisible = true;
        statusNotice = null;

        if (!string.Equals(previous, searchEditor.Text, StringComparison.Ordinal))
        {
            OnQueryChanged();
        }

        return true;
    }

    private bool HandleKeyDown(WindowsUiInputEvent input)
    {
        if (input.Key is null)
        {
            return false;
        }

        WindowsUiKey key = input.Key.Value;

        switch (key)
        {
            case WindowsUiKey.Escape:
                pendingCommand = EmoterCommand.Dismiss;
                return true;

            case WindowsUiKey.Enter:
                if (SelectedEntry is { } selected)
                {
                    pendingCommand = input.Control
                        ? EmoterCommand.Copy(selected.Glyph)
                        : EmoterCommand.Insert(selected.Glyph);
                    return true;
                }

                return false;

            case WindowsUiKey.C when input.Control && !searchEditor.HasSelection:
                if (SelectedEntry is { } copyEntry)
                {
                    pendingCommand = EmoterCommand.Copy(copyEntry.Glyph);
                    return true;
                }

                return false;

            case WindowsUiKey.Left:
                return MoveSelection(-1);

            case WindowsUiKey.Right:
                return MoveSelection(1);

            case WindowsUiKey.Up:
                return MoveSelection(-GridColumns);

            case WindowsUiKey.Down:
                return MoveSelection(GridColumns);

            case WindowsUiKey.PageUp:
                return MoveSelection(-GridColumns * VisibleGridRows);

            case WindowsUiKey.PageDown:
                return MoveSelection(GridColumns * VisibleGridRows);
        }

        if (editorLayout is null)
        {
            return false;
        }

        TextEditorKey? editorKey = MapEditorKey(key);
        if (editorKey is null)
        {
            return false;
        }

        SyncSearchBounds(input.PresentedFrame);
        string previous = searchEditor.Text;
        bool handled = searchEditor.KeyDown(editorKey.Value, input.Control, input.Shift, editorLayout, clipboard);
        if (!handled)
        {
            return false;
        }

        caretVisible = true;
        statusNotice = null;
        if (!string.Equals(previous, searchEditor.Text, StringComparison.Ordinal))
        {
            OnQueryChanged();
        }

        return true;
    }

    private bool MoveSelection(int delta)
    {
        if (matches.Count == 0)
        {
            return false;
        }

        int next = Math.Clamp(selectedIndex + delta, 0, matches.Count - 1);
        bool selectionChanged = next != selectedIndex;
        selectedIndex = next;
        bool scrolled = viewport.EnsureIndexVisible(selectedIndex, matches.Count);
        if (selectionChanged || scrolled)
        {
            statusNotice = null;
            return true;
        }

        return false;
    }

    private void OnQueryChanged()
    {
        RefreshMatches();
        selectedIndex = 0;
        hoveredIndex = -1;
        viewport.Reset();
    }

    private void RefreshMatches()
    {
        matches = EmojiFuzzyMatcher.Search(catalog, searchEditor.Text, recents.Items);
        if (matches.Count == 0)
        {
            selectedIndex = -1;
        }
        else
        {
            selectedIndex = Math.Clamp(selectedIndex, 0, matches.Count - 1);
        }

        viewport.ClampScroll(matches.Count);
    }

    private static TextEditor CreateSearchEditor() =>
        new(string.Empty, SearchStyle, multiLine: false, appearance: SearchAppearance);

    private static TextEditorKey? MapEditorKey(WindowsUiKey key) => key switch
    {
        WindowsUiKey.Backspace => TextEditorKey.Backspace,
        WindowsUiKey.Delete => TextEditorKey.Delete,
        WindowsUiKey.Home => TextEditorKey.Home,
        WindowsUiKey.End => TextEditorKey.End,
        WindowsUiKey.A => TextEditorKey.A,
        WindowsUiKey.C => TextEditorKey.C,
        WindowsUiKey.X => TextEditorKey.X,
        WindowsUiKey.V => TextEditorKey.V,
        WindowsUiKey.Z => TextEditorKey.Z,
        WindowsUiKey.Y => TextEditorKey.Y,
        _ => null
    };

    private void SyncSearchBounds(ElementFrame? frame)
    {
        if (editorLayout is null)
        {
            return;
        }

        if (TryGetSearchBounds(frame, out DrawRect bounds))
        {
            searchEditor.SetBounds(bounds, editorLayout);
        }
        else
        {
            searchEditor.SetBounds(DefaultSearchBounds(), editorLayout);
        }
    }

    private static DrawRect DefaultSearchBounds() =>
        new(ShadowMargin + RootPadding, ShadowMargin + RootPadding, CardWidth - RootPadding * 2f, SearchHeight);

    private static bool TryFindElement(ElementFrame? frame, string localId, out ArrangedElement? element)
    {
        if (frame is not null)
        {
            for (int i = 0; i < frame.Elements.Count; i++)
            {
                ArrangedElement candidate = frame.Elements[i];
                if (string.Equals(candidate.Id, localId, StringComparison.Ordinal))
                {
                    element = candidate;
                    return true;
                }
            }
        }

        element = null;
        return false;
    }

    private static bool IsSearchElement(string? path) =>
        path is not null && (path == SearchElementId || path.EndsWith($"/{SearchElementId}", StringComparison.Ordinal));

    private static bool TryGetSearchBounds(ElementFrame? frame, out DrawRect bounds)
    {
        if (frame is not null)
        {
            IReadOnlyList<ArrangedElement> elements = frame.Elements;
            for (int i = 0; i < elements.Count; i++)
            {
                if (elements[i].Id == SearchElementId)
                {
                    bounds = elements[i].Bounds;
                    return true;
                }
            }
        }

        bounds = default;
        return false;
    }

    private static int ResolveEmojiIndex(ElementFrame? frame, string? elementPath)
    {
        if (frame is null || string.IsNullOrEmpty(elementPath))
        {
            return -1;
        }

        IReadOnlyList<ArrangedElement> elements = frame.Elements;
        for (int i = 0; i < elements.Count; i++)
        {
            if (string.Equals(elements[i].Path, elementPath, StringComparison.Ordinal) &&
                TryParseEmojiAction(elements[i].Options.Interaction?.Action, out int index))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool TryParseEmojiAction(string? action, out int index)
    {
        if (action is not null &&
            action.StartsWith(EmojiActionPrefix, StringComparison.Ordinal) &&
            int.TryParse(action.AsSpan(EmojiActionPrefix.Length), out index))
        {
            return true;
        }

        index = -1;
        return false;
    }
}
