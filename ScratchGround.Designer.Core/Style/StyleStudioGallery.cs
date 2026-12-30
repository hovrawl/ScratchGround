using ScratchGround.Designer.Shell;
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
/// The gallery pans and zooms like the scene canvas (<see cref="PanBy"/>, <see cref="ZoomAt"/>), with its own view so
/// switching tabs keeps each. It is laid out once at the viewport's width and then moved and scaled as a whole, and
/// frames and lettering are painted again at the zoomed density in steps (1x, 1.5x, 2x, 3x, 4x, 6x) so they stay sharp
/// when zoomed in. The title line stays put.
/// </para>
/// <para>
/// Lettering needs the font file the style names, which is found beside the style file. A new style that hasn't been
/// saved, or a font that isn't there, shows a line saying so in place of the samples.
/// </para>
/// </remarks>
internal sealed class StyleStudioGallery
{
    // Lettering over the painted frames, which keep their own colours in either theme.
    private static readonly DrawColor LabelColor = new(0.93f, 0.95f, 0.99f);
    private static readonly TextStyle TitleStyle = new("Segoe UI", 13, 600);
    private static readonly TextStyle CaptionStyle = new("Segoe UI", 11, 600);
    private static readonly TextStyle LabelStyle = new("Segoe UI", 13, 700);

    private readonly Dictionary<(StyleFrameKey Key, float Scale), SlicedFrame> frames = [];
    private readonly Dictionary<string, BakedGlyphSet?> lettering = new(StringComparer.Ordinal);
    private readonly List<string> letteringNotes = [];
    private DesignerTheme look = DesignerTheme.Dark;
    private int paintedRevision = -1;
    private string? referencePath;
    private PixelImage? reference;
    private string? referenceError;
    private int letteredRevision = -1;
    private float letteredScale;

    /// <summary>The smallest and largest zoom.</summary>
    internal const float MinZoom = 0.25f, MaxZoom = 4f;

    // The title line over the gallery, which doesn't move with it.
    private const float TitleHeight = 32;

    /// <summary>How far the gallery is scaled: 1 draws it at its natural size.</summary>
    internal float Zoom { get; private set; } = 1;

    /// <summary>How far the gallery is moved from its place at 100%, in screen units.</summary>
    internal float PanX { get; private set; }

    /// <inheritdoc cref="PanX"/>
    internal float PanY { get; private set; }

    /// <summary>Moves the gallery by a drag's distance.</summary>
    internal void PanBy(float dx, float dy)
    {
        if (float.IsFinite(dx) && float.IsFinite(dy))
        {
            PanX += dx;
            PanY += dy;
        }
    }

    /// <summary>Zooms about the viewport's centre.</summary>
    internal void ZoomBy(float factor) =>
        ZoomAt(factor, LastViewport.X + LastViewport.Width / 2, LastViewport.Y + LastViewport.Height / 2);

    /// <summary>Zooms by <paramref name="factor"/>, keeping the point of the gallery under (<paramref name="x"/>,
    /// <paramref name="y"/>) where it is.</summary>
    internal void ZoomAt(float factor, float x, float y)
    {
        if (!float.IsFinite(factor) || factor <= 0 || !float.IsFinite(x) || !float.IsFinite(y))
        {
            return;
        }

        float zoom = Math.Clamp(Zoom * factor, MinZoom, MaxZoom);
        (float ox, float oy) = Origin(LastViewport);
        float k = zoom / Zoom;
        PanX += (x - ox) * (1 - k);
        PanY += (y - oy) * (1 - k);
        Zoom = zoom;
    }

    /// <summary>Back to 100%, where it was laid out.</summary>
    internal void ResetView()
    {
        Zoom = 1;
        PanX = PanY = 0;
    }

    // Where the gallery's own (0, 0) is on screen.
    private (float X, float Y) Origin(DrawRect vp) => (vp.X + PanX, vp.Y + TitleHeight + PanY);

    // The density frames are painted at for a screen density and zoom: the next step up, so zooming in repaints a few
    // times rather than on every step of a pinch.
    internal static float PaintScaleFor(float pixelScale, float zoom)
    {
        float wanted = MathF.Max(pixelScale, 0.5f) * zoom;
        foreach (float step in new[] { 1f, 1.5f, 2f, 3f, 4f, 6f })
        {
            if (wanted <= step + 0.01f)
            {
                return step;
            }
        }

        return 6f;
    }

    /// <summary>The viewport's bounds when last composed, for tests and input.</summary>
    internal DrawRect LastViewport { get; private set; }

    /// <summary>Paint quickly rather than sharply: the style is changing under a slider.</summary>
    internal bool Draft { get; set; }

    /// <summary>How many frames were painted since the gallery was made, for tests.</summary>
    internal int FramesPainted { get; private set; }

    /// <summary>Splices the gallery's commands into the Designer's frame, over the viewport element.</summary>
    /// <param name="shellFrame">The Designer's arranged frame.</param>
    /// <param name="viewportElementId">The viewport element's id.</param>
    /// <param name="studio">The style.</param>
    /// <param name="pixelScale">The screen's pixels per logical unit.</param>
    /// <param name="theme">The Designer's theme, for the pane behind the frames and the captions; dark when not given.</param>
    /// <param name="text">Measures the names on frames drawn without the style's lettering, to centre them.</param>
    /// <returns>The frame with the gallery drawn over the viewport.</returns>
    /// <remarks>While a slider moves (<see cref="Draft"/>), frames are painted at one pixel a unit, so the picture keeps
    /// up with the finger; letting go paints them sharp.</remarks>
    internal ElementFrame ComposeIntoViewport(ElementFrame shellFrame, string viewportElementId, StyleStudio studio,
        float pixelScale, DesignerTheme? theme = null, ITextMeasurer? text = null)
    {
        measurer = text;
        ArrangedElement? viewport = shellFrame.Elements.FirstOrDefault(e => e.Id == viewportElementId);
        if (viewport is null)
        {
            return shellFrame;
        }

        LastViewport = viewport.Bounds;
        IReadOnlyList<DrawCommand> commands = Commands(viewport.Bounds, studio, pixelScale, theme);
        return Splice(shellFrame, viewport, commands);
    }

    private ITextMeasurer? measurer;

    /// <summary>The gallery's draw commands for a viewport.</summary>
    internal IReadOnlyList<DrawCommand> Commands(DrawRect viewport, StyleStudio studio, float pixelScale,
        DesignerTheme? theme = null)
    {
        look = theme ?? DesignerTheme.Dark;
        LastViewport = viewport;
        StyleRole role = studio.SelectedRole;

        // The gallery is laid out at 100% in its own space, (0, 0) at the top left under the title, then moved and
        // scaled onto the screen. Its origin is kept on the screen's pixel grid so the frames' snapped edges stay on it.
        float screenScale = MathF.Max(pixelScale, 0.5f);
        (float ox, float oy) = Origin(viewport);
        ox = MathF.Round(ox * screenScale) / screenScale;
        oy = MathF.Round(oy * screenScale) / screenScale;
        var content = new DrawRect(0, 0, viewport.Width, MathF.Max(0, viewport.Height - TitleHeight));
        IReadOnlyList<DrawCommand> gallery = Content(content, studio, screenScale * Zoom,
            Draft ? 1 : PaintScaleFor(pixelScale, Zoom));

        var c = new List<DrawCommand>(gallery.Count + 8)
        {
            new PushClipCommand(viewport),
            new RoundedRectangleCommand(viewport, 0, look.GalleryBackdrop),
            new PushClipCommand(viewport with { Y = viewport.Y + TitleHeight, Height = MathF.Max(0, viewport.Height - TitleHeight) }),
        };
        c.AddRange(gallery.Select(command => Preview.PreviewComposer.TransformCommand(command, ox, oy, Zoom, Zoom)));
        c.Add(new PopClipCommand());
        string zoom = MathF.Abs(Zoom - 1) < 0.005f ? string.Empty : $"  •  {MathF.Round(Zoom * 100):0}%";
        c.Add(new TextBoxCommand($"{studio.DisplayName}{(studio.IsDirty ? " (changed)" : string.Empty)}  •  {role}{zoom}",
            TitleStyle, new DrawRect(viewport.X + 16, viewport.Y + 8, MathF.Max(0, viewport.Width - 32), 20), false, look.Kit.Foreground));
        c.Add(new PopClipCommand());
        return c;
    }

    // The gallery at 100%, in its own space: vp starts at (0, 0). Frames are snapped for pixelScale (the screen's
    // density times the zoom) and painted at paintScale.
    private List<DrawCommand> Content(DrawRect vp, StyleStudio studio, float pixelScale, float paintScale)
    {
        if (paintedRevision != studio.Revision)
        {
            frames.Clear();
            paintedRevision = studio.Revision;
        }

        StyleTheme theme = studio.Document.Theme;
        StyleRole role = studio.SelectedRole;
        var c = new List<DrawCommand>();

        float left = vp.X + 24, y = vp.Y + 8, right = vp.Right - 24;
        if (Reference(studio.ReferencePath) is { } picture)
        {
            // The reference takes the right two fifths, scaled to fit, so the frames can be compared beside it.
            float split = MathF.Round(vp.X + vp.Width * 0.6f);
            var area = new DrawRect(split + 8, vp.Y + 8, MathF.Max(0, vp.Right - split - 24), MathF.Max(0, vp.Height - 24));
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
                new DrawRect(vp.X + 16, vp.Bottom - 26, MathF.Max(0, vp.Width - 32), 16), false, look.Kit.Muted));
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
            c.Add(new TextBoxCommand(state.ToString(), CaptionStyle, new DrawRect(x + 14, panelY + 10, 140, 16), false, LabelColor));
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
                CaptionStyle, new DrawRect(left, y, MathF.Max(0, right - left), 16), false, look.Kit.Muted));
        }
        else
        {
            IReadOnlyList<StyleGlyphSetEntry> entries = studio.Document.Text ?? [];
            for (int i = 0; i < sets.Count && i < entries.Count; i++)
            {
                if (sets[i] is not { } set)
                {
                    c.Add(new TextBoxCommand($"{entries[i].Name}: {letteringNotes.ElementAtOrDefault(i) ?? "not drawn"}",
                        CaptionStyle, new DrawRect(left, y, MathF.Max(0, right - left), 16), false, look.Kit.Muted));
                    y += 22;
                    continue;
                }

                float h = MathF.Ceiling(set.CapHeight + set.Descent + 10);
                c.AddRange(StyleText.Commands(set, "Quest Board 1234", new DrawRect(left, y, MathF.Max(0, right - left), h),
                    StyleTextAlign.Start));
                c.Add(new TextBoxCommand($"{entries[i].Name}, {entries[i].Size:0}", CaptionStyle,
                    new DrawRect(MathF.Max(left, right - 160), y + h / 2 - 8, 160, 16), false, look.Kit.Muted));
                y += h + 6;
            }
        }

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

    private float Section(List<DrawCommand> c, string title, float x, float y)
    {
        c.Add(new TextBoxCommand(title.ToUpperInvariant(), CaptionStyle, new DrawRect(x, y, 400, 16), false, look.Kit.Muted));
        return y + 22;
    }

    private float Button(List<DrawCommand> c, SlicedFrame frame, float x, float y, float width, string text,
        BakedGlyphSet? label)
    {
        var bounds = new DrawRect(x, y, width, frame.NaturalSize.Height);
        c.AddRange(frame.Commands(bounds));
        Label(c, text, label, bounds);
        return x + width + 14;
    }

    private void Label(List<DrawCommand> c, string text, BakedGlyphSet? label, DrawRect bounds)
    {
        if (label is not null)
        {
            c.AddRange(StyleText.Commands(label, text, bounds));
            return;
        }

        float inset = measurer is null
            ? 0
            : MathF.Max(0, (bounds.Width - measurer.Measure(text, LabelStyle).Width) / 2);
        c.Add(new TextBoxCommand(text, LabelStyle,
            new DrawRect(bounds.X + inset, bounds.Y + bounds.Height / 2 - 9, bounds.Width - inset, 18), false, LabelColor));
    }

    private SlicedFrame Frame(StyleFrameKey key, StyleTheme theme, float paintScale, float pixelScale)
    {
        if (!frames.TryGetValue((key, paintScale), out SlicedFrame? frame))
        {
            // Keep only the density being drawn, so zooming in and out doesn't hold every step's pictures.
            foreach ((StyleFrameKey, float) stale in frames.Keys.Where(k => k.Scale != paintScale).ToArray())
            {
                frames.Remove(stale);
            }

            frame = new SlicedFrame(StylePainter.Paint(key, theme, paintScale));
            frames[(key, paintScale)] = frame;
            FramesPainted++;
        }

        return frame.ForPixelScale(MathF.Max(pixelScale, 0.5f));
    }

    /// <summary>The style's lettering sets, one per text entry (null where its font couldn't be read).</summary>
    private IReadOnlyList<BakedGlyphSet?> Lettering(StyleStudio studio, float paintScale)
    {
        // A slider doesn't wait for lettering: the last kept is drawn until it is let go.
        if ((letteredRevision == studio.Revision && letteredScale == paintScale) || (Draft && lettering.Count > 0))
        {
            return [.. lettering.Values];
        }

        letteredRevision = studio.Revision;
        letteredScale = paintScale;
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

    /// <summary>Puts drawing over an element, under whatever comes after it.</summary>
    internal static ElementFrame Splice(ElementFrame frame, ArrangedElement viewport, IReadOnlyList<DrawCommand> injected)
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
