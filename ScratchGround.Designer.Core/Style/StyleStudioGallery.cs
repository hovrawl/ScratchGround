using ScratchGround.Style;

namespace ScratchGround.Designer.Style;

/// <summary>
/// The Style Studio's canvas: every kind of frame the open style makes, painted live from its theme and drawn into the
/// Designer's viewport, with the style's lettering under them.
/// </summary>
/// <remarks>
/// <para>
/// The gallery paints frames with <see cref="StylePainter"/> directly (no atlas), at the screen's density rounded up
/// to 1 or 2, and keeps them until the style changes (<see cref="StyleStudio.Revision"/>). Only what is shown is
/// painted: the selected role's frames in each state, and one button per role, about twenty frames. Painting a frame
/// takes milliseconds, so an edit repaints in well under a second.
/// </para>
/// <para>
/// Lettering needs the font file the style names, which is found beside the style file. A new style that hasn't been
/// saved, or a font that isn't there, shows a line saying so in place of the samples.
/// </para>
/// </remarks>
internal sealed class StyleStudioGallery
{
    private static readonly DrawColor Backdrop = new(0.16f, 0.18f, 0.24f);
    private static readonly DrawColor Caption = new(0.70f, 0.76f, 0.86f);
    private static readonly DrawColor TitleColor = new(0.93f, 0.95f, 0.99f);
    private static readonly TextStyle TitleStyle = new("Segoe UI", 13, 600);
    private static readonly TextStyle CaptionStyle = new("Segoe UI", 11, 600);
    private static readonly TextStyle LabelStyle = new("Segoe UI", 13, 700);

    private readonly Dictionary<(StyleFrameKey Key, float Scale), SlicedFrame> frames = [];
    private readonly Dictionary<string, BakedGlyphSet?> lettering = new(StringComparer.Ordinal);
    private readonly List<string> letteringNotes = [];
    private int paintedRevision = -1;
    private string? referencePath;
    private PixelImage? reference;
    private string? referenceError;
    private int letteredRevision = -1;

    /// <summary>The viewport's bounds when last composed, for tests and input.</summary>
    internal DrawRect LastViewport { get; private set; }

    /// <summary>How many frames were painted since the gallery was made, for tests.</summary>
    internal int FramesPainted { get; private set; }

    /// <summary>Splices the gallery's commands into the Designer's frame, over the viewport element.</summary>
    /// <param name="shellFrame">The Designer's arranged frame.</param>
    /// <param name="viewportElementId">The viewport element's id.</param>
    /// <param name="studio">The style.</param>
    /// <param name="pixelScale">The screen's pixels per logical unit.</param>
    /// <returns>The frame with the gallery drawn over the viewport.</returns>
    internal ElementFrame ComposeIntoViewport(ElementFrame shellFrame, string viewportElementId, StyleStudio studio,
        float pixelScale)
    {
        ArrangedElement? viewport = shellFrame.Elements.FirstOrDefault(e => e.Id == viewportElementId);
        if (viewport is null)
        {
            return shellFrame;
        }

        LastViewport = viewport.Bounds;
        IReadOnlyList<DrawCommand> commands = Commands(viewport.Bounds, studio, pixelScale);
        return Splice(shellFrame, viewport, commands);
    }

    /// <summary>The gallery's draw commands for a viewport.</summary>
    internal IReadOnlyList<DrawCommand> Commands(DrawRect vp, StyleStudio studio, float pixelScale)
    {
        float paintScale = pixelScale > 1.01f ? 2 : 1;
        if (paintedRevision != studio.Revision)
        {
            frames.Clear();
            paintedRevision = studio.Revision;
        }

        StyleTheme theme = studio.Document.Theme;
        StyleRole role = studio.SelectedRole;
        var c = new List<DrawCommand>
        {
            new PushClipCommand(vp),
            new RoundedRectangleCommand(vp, 0, Backdrop),
            new TextBoxCommand($"Style Studio: {studio.DisplayName}{(studio.IsDirty ? " (changed)" : string.Empty)}  •  {role}",
                TitleStyle, new DrawRect(vp.X + 16, vp.Y + 8, MathF.Max(0, vp.Width - 32), 20), false, TitleColor),
        };

        float left = vp.X + 24, y = vp.Y + 40, right = vp.Right - 24;
        if (Reference(studio.ReferencePath) is { } picture)
        {
            // The reference takes the right two fifths, scaled to fit, so the frames can be compared beside it.
            float split = MathF.Round(vp.X + vp.Width * 0.6f);
            var area = new DrawRect(split + 8, vp.Y + 40, MathF.Max(0, vp.Right - split - 24), MathF.Max(0, vp.Height - 56));
            float k = MathF.Min(area.Width / picture.Width, area.Height / picture.Height);
            if (k > 0)
            {
                float w = picture.Width * k, h = picture.Height * k;
                c.Add(new ImageCommand(new DrawRect(MathF.Round(area.X + (area.Width - w) / 2), MathF.Round(area.Y), w, h), picture));
            }

            right = split - 8;
        }
        else if (referenceError is not null && studio.ReferencePath is not null)
        {
            c.Add(new TextBoxCommand($"{Path.GetFileName(studio.ReferencePath)}: {referenceError}", CaptionStyle,
                new DrawRect(vp.X + 16, vp.Bottom - 26, MathF.Max(0, vp.Width - 32), 16), false, Caption));
        }
        // Buttons are labelled with the style's "label" lettering, else its smallest, else the Designer's font.
        IReadOnlyList<BakedGlyphSet?> baked = Lettering(studio, paintScale);
        BakedGlyphSet? label = baked.FirstOrDefault(s => s?.Name == "label")
                               ?? baked.Where(s => s is not null && s.Size <= 22).OrderBy(s => s!.Size).FirstOrDefault();

        // Buttons of the selected role in each state, then at each size.
        y = Section(c, "Buttons", left, y);
        float x = left;
        foreach (StyleState state in new[] { StyleState.Normal, StyleState.Pressed, StyleState.Disabled })
        {
            x = Button(c, Frame(new StyleFrameKey(StyleRecipeKind.Button, role, state, StyleSizeClass.Medium), theme, paintScale, pixelScale),
                x, y, 150, state.ToString(), label);
        }

        float rowHeight = theme.Sizes.Medium;
        x = left;
        float sizesY = y + rowHeight + 16;
        foreach (StyleSizeClass size in new[] { StyleSizeClass.Small, StyleSizeClass.Medium, StyleSizeClass.Large })
        {
            x = Button(c, Frame(new StyleFrameKey(StyleRecipeKind.Button, role, StyleState.Normal, size), theme, paintScale, pixelScale),
                x, sizesY + (theme.Sizes.Large - theme.Sizes[size]) / 2, 150, size.ToString(), label);
        }

        y = sizesY + theme.Sizes.Large + 18;

        // One button for every role, so a palette change shows against the others.
        y = Section(c, "Every role", left, y);
        x = left;
        float rowY = y;
        foreach (StyleRole each in StyleStudio.Roles)
        {
            if (x + 112 > right)
            {
                x = left;
                rowY += theme.Sizes.Small + 12;
            }

            x = Button(c, Frame(new StyleFrameKey(StyleRecipeKind.Button, each, StyleState.Normal, StyleSizeClass.Small), theme, paintScale, pixelScale),
                x, rowY, 104, each switch { StyleRole.NeutralDark => "Dark", StyleRole.AccentGreen => "Green", _ => each.ToString() },
                label);
        }

        y = rowY + theme.Sizes.Small + 18;

        // Panels, tabs, badges, a ribbon and a bar, all in the selected role.
        y = Section(c, "Panels, tabs, badges, ribbon and bar", left, y);
        float panelY = y;
        x = left;
        foreach (StyleState state in new[] { StyleState.Normal, StyleState.Selected })
        {
            SlicedFrame panel = Frame(new StyleFrameKey(StyleRecipeKind.Panel, role, state, StyleSizeClass.Medium), theme, paintScale, pixelScale);
            c.AddRange(panel.Commands(new DrawRect(x, panelY, 170, 110)));
            c.Add(new TextBoxCommand(state.ToString(), CaptionStyle, new DrawRect(x + 14, panelY + 10, 140, 16), false, Caption));
            x += 186;
        }

        float column = x;
        float tabY = panelY;
        foreach (StyleState state in new[] { StyleState.Normal, StyleState.Selected })
        {
            SlicedFrame tab = Frame(new StyleFrameKey(StyleRecipeKind.Tab, role, state, StyleSizeClass.Small), theme, paintScale, pixelScale);
            column = Button(c, tab, column, tabY, 96, state == StyleState.Selected ? "On" : "Tab", label);
        }

        float badgeY = tabY + theme.Sizes.Small + 14;
        float bx = x;
        foreach (StyleRecipeKind kind in new[] { StyleRecipeKind.RoundBadge, StyleRecipeKind.DiamondBadge })
        {
            SlicedFrame badge = Frame(new StyleFrameKey(kind, role, StyleState.Normal, StyleSizeClass.Medium), theme, paintScale, pixelScale);
            (float w, float h) = badge.NaturalSize;
            c.AddRange(badge.Commands(new DrawRect(bx, badgeY, w, h)));
            Label(c, "3", label, new DrawRect(bx, badgeY, w, h));
            bx += w + 14;
        }

        SlicedFrame ribbon = Frame(new StyleFrameKey(StyleRecipeKind.Ribbon, role, StyleState.Normal, StyleSizeClass.Small), theme, paintScale, pixelScale);
        Button(c, ribbon, bx, badgeY + (theme.Sizes.Medium - theme.Sizes.Small) / 2, 130, "Quest Board", label);

        float barY = panelY + 110 + 16;
        SlicedFrame track = Frame(new StyleFrameKey(StyleRecipeKind.BarBody, StyleRole.NeutralDark, StyleState.Normal, StyleSizeClass.Small), theme, paintScale, pixelScale);
        SlicedFrame fill = Frame(new StyleFrameKey(StyleRecipeKind.BarBody, role, StyleState.Normal, StyleSizeClass.Small), theme, paintScale, pixelScale);
        var barBounds = new DrawRect(left, barY, 356, 16);
        c.AddRange(track.Commands(barBounds));
        c.Add(new PushClipCommand(barBounds with { Width = barBounds.Width * 0.62f }));
        c.AddRange(fill.Commands(barBounds));
        c.Add(new PopClipCommand());
        y = MathF.Max(barY + 16, badgeY + theme.Sizes.Medium) + 22;

        // The style's lettering.
        y = Section(c, "Lettering", left, y);
        IReadOnlyList<BakedGlyphSet?> sets = Lettering(studio, paintScale);
        if (sets.Count == 0)
        {
            c.Add(new TextBoxCommand(letteringNotes.Count > 0 ? letteringNotes[0] : "This style has no lettering.",
                CaptionStyle, new DrawRect(left, y, MathF.Max(0, right - left), 16), false, Caption));
        }
        else
        {
            IReadOnlyList<StyleGlyphSetEntry> entries = studio.Document.Text ?? [];
            for (int i = 0; i < sets.Count && i < entries.Count; i++)
            {
                if (sets[i] is not { } set)
                {
                    c.Add(new TextBoxCommand($"{entries[i].Name}: {letteringNotes.ElementAtOrDefault(i) ?? "not drawn"}",
                        CaptionStyle, new DrawRect(left, y, MathF.Max(0, right - left), 16), false, Caption));
                    y += 22;
                    continue;
                }

                float h = MathF.Ceiling(set.CapHeight + set.Descent + 10);
                c.AddRange(StyleText.Commands(set, "Quest Board 1234", new DrawRect(left, y, MathF.Max(0, right - left), h),
                    StyleTextAlign.Start));
                c.Add(new TextBoxCommand($"{entries[i].Name}, {entries[i].Size:0}", CaptionStyle,
                    new DrawRect(MathF.Max(left, right - 160), y + h / 2 - 8, 160, 16), false, Caption));
                y += h + 6;
            }
        }

        c.Add(new PopClipCommand());
        return c;
    }

    private PixelImage? Reference(string? path)
    {
        if (!string.Equals(path, referencePath, StringComparison.Ordinal))
        {
            referencePath = path;
            reference = null;
            referenceError = null;
            if (path is not null)
            {
                try
                {
                    reference = PngReader.Read(File.ReadAllBytes(path));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    referenceError = ex.Message;
                }
            }
        }

        return reference;
    }

    private static float Section(List<DrawCommand> c, string title, float x, float y)
    {
        c.Add(new TextBoxCommand(title.ToUpperInvariant(), CaptionStyle, new DrawRect(x, y, 400, 16), false, Caption));
        return y + 22;
    }

    private static float Button(List<DrawCommand> c, SlicedFrame frame, float x, float y, float width, string text,
        BakedGlyphSet? label)
    {
        var bounds = new DrawRect(x, y, width, frame.NaturalSize.Height);
        c.AddRange(frame.Commands(bounds));
        Label(c, text, label, bounds);
        return x + width + 14;
    }

    private static void Label(List<DrawCommand> c, string text, BakedGlyphSet? label, DrawRect bounds)
    {
        if (label is not null)
        {
            c.AddRange(StyleText.Commands(label, text, bounds));
            return;
        }

        c.Add(new TextBoxCommand(text, LabelStyle, new DrawRect(bounds.X, bounds.Y + bounds.Height / 2 - 9, bounds.Width, 18),
            false, TitleColor));
    }

    private SlicedFrame Frame(StyleFrameKey key, StyleTheme theme, float paintScale, float pixelScale)
    {
        if (!frames.TryGetValue((key, paintScale), out SlicedFrame? frame))
        {
            frame = new SlicedFrame(StylePainter.Paint(key, theme, paintScale));
            frames[(key, paintScale)] = frame;
            FramesPainted++;
        }

        return frame.ForPixelScale(MathF.Max(pixelScale, 0.5f));
    }

    /// <summary>The style's lettering sets, one per text entry (null where its font couldn't be read).</summary>
    private IReadOnlyList<BakedGlyphSet?> Lettering(StyleStudio studio, float paintScale)
    {
        if (letteredRevision == studio.Revision)
        {
            return [.. lettering.Values];
        }

        letteredRevision = studio.Revision;
        lettering.Clear();
        letteringNotes.Clear();
        IReadOnlyList<StyleGlyphSetEntry> entries = studio.Document.Text ?? [];
        if (entries.Count == 0)
        {
            return [];
        }

        string? folder = studio.FilePath is null ? null : Path.GetDirectoryName(studio.FilePath);
        if (folder is null)
        {
            letteringNotes.Add("Save the style beside its font to see its lettering.");
            return [];
        }

        var fonts = new Dictionary<string, StyleFont?>(StringComparer.Ordinal);
        try
        {
            foreach (StyleGlyphSetEntry entry in entries)
            {
                BakedGlyphSet? set = null;
                string note = "not drawn";
                StyleFontEntry? fontEntry = studio.Document.Fonts?.FirstOrDefault(f => f.Name == entry.Font);
                if (fontEntry is null)
                {
                    note = $"no font named {entry.Font}";
                }
                else
                {
                    if (!fonts.TryGetValue(fontEntry.Name, out StyleFont? font))
                    {
                        font = TryLoadFont(Path.Combine(folder, fontEntry.File));
                        fonts[fontEntry.Name] = font;
                    }

                    if (font is null)
                    {
                        note = $"{fontEntry.File} wasn't found beside the style";
                    }
                    else
                    {
                        // The gallery samples one line, so it bakes only the characters it shows.
                        set = GlyphBaker.Bake(font, entry.Name, "Quest Board 1234" + "NormalPressedDisabledSmallMediumLargeTabOn3DarkGreen"
                                                                + string.Concat(StyleStudio.Roles.Select(r => r.ToString())),
                            entry.Size, entry.ResolveStyle(studio.Document.Theme), paintScale);
                    }
                }

                lettering[entry.Name] = set;
                letteringNotes.Add(note);
            }
        }
        finally
        {
            foreach (StyleFont? font in fonts.Values)
            {
                font?.Dispose();
            }
        }

        return [.. lettering.Values];
    }

    private static StyleFont? TryLoadFont(string path)
    {
        try
        {
            return File.Exists(path) ? new StyleFont(File.ReadAllBytes(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    private static ElementFrame Splice(ElementFrame frame, ArrangedElement viewport, IReadOnlyList<DrawCommand> injected)
    {
        int insertionIndex = -1;
        for (int i = 0; i < frame.CommandSources.Count; i++)
        {
            if (frame.CommandSources[i].ElementPath == viewport.Path)
            {
                insertionIndex = i + 1;
            }
        }

        if (insertionIndex < 0)
        {
            return frame;
        }

        var commands = new List<DrawCommand>(frame.Commands.Count + injected.Count);
        commands.AddRange(frame.Commands.Take(insertionIndex));
        commands.AddRange(injected);
        commands.AddRange(frame.Commands.Skip(insertionIndex));
        var sources = new List<DrawCommandSource>(frame.CommandSources.Count + injected.Count);
        sources.AddRange(frame.CommandSources.Take(insertionIndex));
        sources.AddRange(Enumerable.Repeat(new DrawCommandSource(viewport.Path), injected.Count));
        sources.AddRange(frame.CommandSources.Skip(insertionIndex));
        return frame with { Commands = Array.AsReadOnly(commands.ToArray()), CommandSources = Array.AsReadOnly(sources.ToArray()) };
    }
}
