using Scratch.Library.Models;
using Scratch.Library.Services;
using ScratchGround;
using static Scratch.Library.LibraryTheme;

namespace Scratch.Library;

// How the library is laid out. Two arrangements of the same pieces, chosen from the viewport:
// - Horizontal (wide and landscape): groups in a sidebar on the left, books in a grid of cards on the right.
// - Vertical (portrait, or narrower than 720): groups as a row of chips under the top bar, books in one or two
//   columns below.
// Both scroll instead of paging, and keep the same element ids, so a rotation keeps the scroll position.
public sealed partial class LibraryScene
{
    private const float SidebarWidth = 248;
    private const float WideCardMinimum = 300;
    private const float NarrowCardMinimum = 300;

    private float viewWidth = 1120;
    private bool vertical;

    private float Control => touchSizes ? 36 : 30;
    private float Pad => vertical ? 12 : 16;

    /// <summary>Describes the whole library for one frame.</summary>
    public void Describe(UiBuilder ui)
    {
        UiViewport viewport = ui.Viewport;
        viewWidth = viewport.IsKnown ? viewport.Width : 1120;
        vertical = viewWidth < 720 || (viewport.IsKnown && viewport.IsPortrait);
        bool window = platform.HasWindowControls;
        using (ui.OpenElement("root", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow
                   },
                   Background = new ElementBackground(WindowSurface, window ? 12 : 0),
                   Border = window ? new ElementBorder(PanelBorder, 1, 12) : null
               }))
        {
            DescribeTopBar(ui);
            using (ui.OpenElement("body", new ElementOptions
                   {
                       Layout = new ElementLayout(vertical ? ElementDirection.Column : ElementDirection.Row)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                IReadOnlyList<BookGroup> groups = BookGrouping.GetGroups(books);
                string groupKey = groups.Any(group => group.Key == selectedGroupKey) ? selectedGroupKey : "all";
                if (books.Count > 0)
                {
                    if (vertical)
                    {
                        DescribeChips(ui, groups, groupKey);
                    }
                    else
                    {
                        DescribeSidebar(ui, groups, groupKey);
                    }
                }

                DescribeContent(ui, groups, groupKey);
            }

            DescribeOverlays(ui, viewport);
        }
    }

    private void DescribeTopBar(UiBuilder ui)
    {
        bool window = platform.HasWindowControls;
        using (ui.OpenElement("topbar", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fit,
                       Sides = new ElementPadding(Pad, 10, window ? 10 : Pad, 10),
                       AlignY = ElementAlign.Center
                   },
                   Background = new ElementBackground(ChromeSurface, window ? 12 : 0)
               }))
        {
            using (ui.OpenElement("drag-region", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 10)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(Control),
                           AlignY = ElementAlign.Center
                       },
                       // On Windows the title area moves the window; the scene looks for this id on a press.
                       Interaction = window ? new ElementInteraction("drag-window") : null
                   }))
            {
                IconSlot(ui, "app-icon", LibraryIcon.Books, AccentBorder, 20);
                Text(ui, "title", "Scratch Library", Title, Foreground);
            }

            if (catalogLoaded && books.Count > 0)
            {
                IconButton(ui, "add-book", LibraryIcon.Plus, viewWidth >= 460 ? "Add license" : null, "add-book",
                    ButtonKind.Accent, enabled: !IsWorking);
            }

            if (window)
            {
                IconButton(ui, "minimize", LibraryIcon.Minimize, null, "minimize", ButtonKind.Quiet);
                IconButton(ui, "close", LibraryIcon.Close, null, "close", ButtonKind.Quiet);
            }
        }
    }

    private void DescribeSidebar(UiBuilder ui, IReadOnlyList<BookGroup> groups, string groupKey)
    {
        using (ui.OpenElement("sidebar", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Fixed(SidebarWidth),
                       Height = ElementSize.Grow
                   },
                   Background = new ElementBackground(PanelSurface)
               }))
        {
            using (ui.OpenElement("groups", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 10, Gap: 2)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       },
                       Clip = sidebar.Clip(horizontal: false)
                   }))
            {
                foreach ((string section, BookGroup[] items) in Sections(groups))
                {
                    if (section.Length > 0)
                    {
                        using (ui.OpenElement("section-" + section, new ElementOptions
                               {
                                   Layout = new ElementLayout
                                   {
                                       Width = ElementSize.Grow,
                                       Sides = new ElementPadding(10, 14, 10, 4)
                                   }
                               }))
                        {
                            Text(ui, "label", section.ToUpperInvariant(), Section, Muted);
                        }
                    }

                    foreach (BookGroup group in items)
                    {
                        DescribeGroupRow(ui, group, group.Key == groupKey);
                    }
                }
            }

            if (books.Any(SampleBooks.IsSample))
            {
                using (ui.OpenElement("sidebar-footer", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column, Padding: 10)
                           {
                               Width = ElementSize.Grow
                           }
                       }))
                {
                    IconButton(ui, "remove-samples", LibraryIcon.Trash, "Remove sample books", "remove-samples",
                        ButtonKind.Quiet, enabled: !IsWorking, grow: true);
                }
            }
        }
    }

    private void DescribeGroupRow(UiBuilder ui, BookGroup group, bool selected)
    {
        using (ui.OpenElement("group-" + group.Key, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 10)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(Control + 2),
                       Sides = new ElementPadding(10, 0, 10, 0),
                       AlignY = ElementAlign.Center
                   },
                   Background = selected ? new ElementBackground(AccentFill, 7) : null,
                   Interaction = new ElementInteraction("group:" + group.Key, 7)
               }))
        {
            IconSlot(ui, "icon", GroupIcon(group.Key), selected ? Foreground : Muted, 16);
            using (ui.OpenElement("name", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true } },
                       Text = new ElementText(Shorten(GroupLabel(group), 26), Body, Foreground)
                   }))
            {
            }

            Text(ui, "count", group.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), Caption,
                selected ? Foreground : Muted);
        }
    }

    private void DescribeChips(UiBuilder ui, IReadOnlyList<BookGroup> groups, string groupKey)
    {
        using (ui.OpenElement("chips", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fit,
                       Sides = new ElementPadding(Pad, 10, Pad, 2)
                   },
                   Clip = chips.Clip(horizontal: true)
               }))
        {
            foreach ((_, BookGroup[] items) in Sections(groups))
            {
                foreach (BookGroup group in items)
                {
                    bool selected = group.Key == groupKey;
                    float height = Control;
                    using (ui.OpenElement("group-" + group.Key, new ElementOptions
                           {
                               Layout = new ElementLayout(ElementDirection.Row, Gap: 7)
                               {
                                   Width = ElementSize.Fit,
                                   Height = ElementSize.Fixed(height),
                                   Sides = new ElementPadding(12, 0, 14, 0),
                                   AlignY = ElementAlign.Center
                               },
                               Background = new ElementBackground(selected ? AccentFill : ButtonSurface, height / 2),
                               Border = new ElementBorder(selected ? AccentBorder : ControlBorder, 1, height / 2),
                               Interaction = new ElementInteraction("group:" + group.Key, height / 2)
                           }))
                    {
                        IconSlot(ui, "icon", GroupIcon(group.Key), selected ? Foreground : Muted, 14);
                        Text(ui, "name", Shorten(GroupLabel(group), 24), Button, Foreground);
                        Text(ui, "count", group.Count.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            Caption, selected ? Foreground : Muted);
                    }
                }
            }
        }
    }

    private void DescribeContent(UiBuilder ui, IReadOnlyList<BookGroup> groups, string groupKey)
    {
        using (ui.OpenElement("content", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 12)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                       Sides = new ElementPadding(Pad, vertical ? 10 : Pad, Pad, Pad + 8)
                   },
                   Clip = content.Clip(horizontal: false)
               }))
        {
            if (!catalogLoaded)
            {
                if (!IsWorking)
                {
                    DescribeMessage(ui, "Couldn't open your library.",
                        "The saved list of books couldn't be read. Try again, or add a license to start over.",
                        ("reload", "Try again", LibraryIcon.Books, ButtonKind.Accent));
                }

                return;
            }

            if (books.Count == 0)
            {
                DescribeMessage(ui, "Your library is empty",
                    "Add an LCPL license file to bring a book in, or try the sample shelf to see how the library looks.",
                    ("add-book", "Add license", LibraryIcon.Plus, ButtonKind.Accent),
                    ("add-samples", "Try sample books", LibraryIcon.Sparkle, ButtonKind.Normal));
                return;
            }

            BookGroup current = groups.FirstOrDefault(group => group.Key == groupKey) ?? groups[0];
            IReadOnlyList<Book> filtered = BookGrouping.Filter(books, current.Key);
            using (ui.OpenElement("heading", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           AlignY = ElementAlign.Center
                       }
                   }))
            {
                using (ui.OpenElement("name", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true } },
                           Text = new ElementText(Shorten(GroupLabel(current), 48), Heading, Foreground)
                       }))
                {
                }

                Text(ui, "count", filtered.Count == 1 ? "1 book" : $"{filtered.Count} books", Caption, Muted);
            }

            int columns = Columns();
            for (int row = 0; row * columns < filtered.Count; row++)
            {
                using (ui.OpenElement("row-" + row, new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Gap: 12) { Width = ElementSize.Grow }
                       }))
                {
                    for (int column = 0; column < columns; column++)
                    {
                        int index = row * columns + column;
                        if (index < filtered.Count)
                        {
                            DescribeCard(ui, filtered[index], CardWidth(columns));
                        }
                        else
                        {
                            using (ui.OpenElement("filler-" + column, new ElementOptions
                                   {
                                       Layout = new ElementLayout { Width = ElementSize.Grow }
                                   }))
                            {
                            }
                        }
                    }
                }
            }
        }
    }

    private int Columns()
    {
        float inner = ContentInnerWidth();
        float minimum = vertical ? NarrowCardMinimum : WideCardMinimum;
        if (vertical && viewWidth < 600)
        {
            return 1;
        }

        return Math.Clamp((int)((inner + 12) / (minimum + 12)), 1, 4);
    }

    private float ContentInnerWidth() => (vertical ? viewWidth : viewWidth - SidebarWidth) - 2 * Pad;

    private float CardWidth(int columns) => (ContentInnerWidth() - 12 * (columns - 1)) / columns;

    private void DescribeCard(UiBuilder ui, Book book, float cardWidth)
    {
        bool selected = book.Key == selectedKey;
        bool small = cardWidth < 360 && vertical;
        float coverWidth = small ? 76 : 84;
        float coverHeight = small ? 110 : 124;
        float infoWidth = cardWidth - 24 - coverWidth - 12;
        using (ui.OpenElement("card-" + book.Key, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Padding: 12, Gap: 12)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fit
                   },
                   Background = new ElementBackground(selected ? CardSelected : CardSurface, 10),
                   Border = new ElementBorder(selected ? AccentBorder : PanelBorder, 1, 10),
                   Interaction = new ElementInteraction("select:" + book.Key, 10)
               }))
        {
            DescribeCover(ui, book, coverWidth, coverHeight);
            using (ui.OpenElement("info", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Gap: 4)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow
                       }
                   }))
            {
                WrappedText(ui, "title", Shorten(book.Title, 90), BodyStrong, Foreground);
                if (book.Authors is { } authors)
                {
                    WrappedText(ui, "authors", Shorten(authors, 70), Caption, Muted);
                }

                WrappedText(ui, "publisher", Shorten(book.Publisher ?? "From " + book.Provider, 60), Caption, Muted);
                DescribeBadges(ui, book);
                Spacer(ui, "push");
                DescribeCardFooter(ui, book, infoWidth);
            }
        }
    }

    private void DescribeBadges(UiBuilder ui, Book book)
    {
        bool sample = SampleBooks.IsSample(book);
        if (book.ManualGroup is null && !sample)
        {
            return;
        }

        using (ui.OpenElement("badges", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 6) { Width = ElementSize.Grow, Sides = new ElementPadding(0, 4, 0, 0) }
               }))
        {
            if (book.ManualGroup is { } group)
            {
                Badge(ui, "group", LibraryIcon.Tag, Shorten(group, 22));
            }

            if (sample)
            {
                Badge(ui, "sample", LibraryIcon.Sparkle, "Sample");
            }
        }
    }

    private void Badge(UiBuilder ui, string id, LibraryIcon icon, string label)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 5)
                   {
                       Height = ElementSize.Fixed(22),
                       Sides = new ElementPadding(7, 0, 9, 0),
                       AlignY = ElementAlign.Center
                   },
                   Background = new ElementBackground(ButtonSurface, 11)
               }))
        {
            IconSlot(ui, "icon", icon, Muted, 12);
            Text(ui, "label", label, Caption, Foreground);
        }
    }

    private void DescribeCardFooter(UiBuilder ui, Book book, float infoWidth)
    {
        if (downloadKey == book.Key)
        {
            DescribeDownloadProgress(ui);
            return;
        }

        if (metadataLookupKey == book.Key)
        {
            WrappedText(ui, "status", "Looking up the book's details online…", Caption, Muted);
            return;
        }

        if (book.MetadataWarning is { } warning)
        {
            WrappedText(ui, "status", Shorten(warning, 110), Caption, Muted);
        }

        bool sample = SampleBooks.IsSample(book);
        bool unlock = platform.CanExport && book.Downloaded && !sample;
        bool failed = failedDownloads.TryGetValue(book.Key, out Uri? link);
        bool attach = !sample && (failed || !book.Downloaded);
        bool openLink = failed && link is not null;
        var actions = new List<(string Id, LibraryIcon Icon, string Label, string Action, ButtonKind Kind)>();
        if (openLink)
        {
            actions.Add(("open-link", LibraryIcon.Link, "Open link", "open-link:" + book.Key, ButtonKind.Accent));
        }
        else if (!sample)
        {
            actions.Add(("download", LibraryIcon.Download, book.Downloaded ? "Again" : "Download", "download:" + book.Key,
                ButtonKind.Normal));
        }

        if (attach)
        {
            actions.Add(("attach", LibraryIcon.Folder, "Add file", "attach:" + book.Key, ButtonKind.Normal));
        }

        actions.Add(("set-group", LibraryIcon.Tag, "Group", "set-group:" + book.Key, ButtonKind.Normal));
        if (unlock)
        {
            actions.Add(("decrypt", LibraryIcon.Unlock, "Unlock", "decrypt:" + book.Key, ButtonKind.Normal));
        }

        actions.Add(("remove", LibraryIcon.Trash, "Remove", "remove:" + book.Key, ButtonKind.Quiet));

        // Labels where they fit on one row; else two rows with labels; else one row of icons.
        static float RowWidth(int count) => 104 * count + 8 * (count - 1);
        int perRow = RowWidth(actions.Count) <= infoWidth ? actions.Count
            : RowWidth((actions.Count + 1) / 2) <= infoWidth ? (actions.Count + 1) / 2
            : actions.Count;
        bool labels = RowWidth(perRow) <= infoWidth;
        bool enabled = !IsWorking;
        for (int row = 0; row * perRow < actions.Count; row++)
        {
            using (ui.OpenElement(row == 0 ? "actions" : "actions-" + row, new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Sides = new ElementPadding(0, row == 0 ? 6 : 0, 0, 0)
                       }
                   }))
            {
                foreach ((string id, LibraryIcon icon, string label, string action, ButtonKind kind) in
                         actions.Skip(row * perRow).Take(perRow))
                {
                    IconButton(ui, id, icon, labels ? label : null, action, kind, enabled);
                }
            }
        }
    }

    private void DescribeDownloadProgress(UiBuilder ui)
    {
        DownloadProgress progress = displayedProgress ?? new DownloadProgress(0, null);
        string text = progress.TotalBytes is > 0 and var total
            ? $"{progress.Fraction:P0} · {FormatBytes(progress.ReceivedBytes)} of {FormatBytes(total)}"
            : $"{FormatBytes(progress.ReceivedBytes)} so far";
        WrappedText(ui, "status", "Downloading · " + text, Caption, Muted);
        using (ui.OpenElement("progress", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 10)
                   {
                       Width = ElementSize.Grow,
                       AlignY = ElementAlign.Center
                   }
               }))
        {
            using (ui.OpenElement("track", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Row)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Fixed(6)
                       },
                       Background = new ElementBackground(PanelBorder, 3)
                   }))
            {
                // Without a total the bar runs back and forth, so it still shows that something is happening.
                float fraction = (float)(progress.Fraction ?? 0.25);
                if (progress.Fraction is null)
                {
                    double phase = now % 1.6 / 1.6;
                    using (ui.OpenElement("lead", new ElementOptions
                           {
                               Layout = new ElementLayout
                               {
                                   Width = ElementSize.Percent((float)(phase * 0.75)),
                                   Height = ElementSize.Grow
                               }
                           }))
                    {
                    }
                }

                using (ui.OpenElement("fill", new ElementOptions
                       {
                           Layout = new ElementLayout
                           {
                               Width = ElementSize.Percent(Math.Clamp(fraction, 0.02f, 1f)),
                               Height = ElementSize.Grow
                           },
                           Background = new ElementBackground(LibraryTheme.Progress, 3)
                       }))
                {
                }
            }

            IconButton(ui, "cancel", LibraryIcon.Close,
                cancellation?.IsCancellationRequested == true ? "Stopping…" : "Cancel", "cancel", ButtonKind.Normal);
        }
    }

    private void DescribeCover(UiBuilder ui, Book book, float width, float height)
    {
        PixelImage? image = book.CoverFileName is { } fileName &&
                            coverCache.TryGetValue(book.Key, out CachedCover? cached) &&
                            string.Equals(cached.FileName, fileName, StringComparison.Ordinal)
            ? cached.Image
            : null;
        if (image is { } pixels)
        {
            using (ui.OpenElement("cover", new ElementOptions
                   {
                       Layout = new ElementLayout
                       {
                           Width = ElementSize.Fixed(width),
                           Height = ElementSize.Fixed(height),
                           AlignX = ElementAlign.Center,
                           AlignY = ElementAlign.Center
                       },
                       Background = new ElementBackground(PanelBorder, 4)
                   }))
            {
                float scale = Math.Min(width / pixels.Width, height / pixels.Height);
                using (ui.OpenElement("image", new ElementOptions
                       {
                           Layout = new ElementLayout
                           {
                               Width = ElementSize.Fixed(pixels.Width * scale),
                               Height = ElementSize.Fixed(pixels.Height * scale)
                           },
                           Image = new ElementImage(pixels)
                       }))
                {
                }
            }

            return;
        }

        // No cover to show: a cloth-coloured cover with the title and author, so the shelf still reads at a glance.
        DrawColor cloth = CoverColors[(int)(Convert.ToUInt32(book.Key[..8], 16) % (uint)CoverColors.Length)];
        using (ui.OpenElement("cover", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row)
                   {
                       Width = ElementSize.Fixed(width),
                       Height = ElementSize.Fixed(height)
                   },
                   Background = new ElementBackground(cloth, 4),
                   Border = new ElementBorder(new DrawColor(1f, 1f, 1f, 0.10f), 1, 4)
               }))
        {
            using (ui.OpenElement("spine", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(5), Height = ElementSize.Grow },
                       Background = new ElementBackground(new DrawColor(0f, 0f, 0f, 0.28f), 3)
                   }))
            {
            }

            using (ui.OpenElement("text", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Gap: 4)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow,
                           Sides = new ElementPadding(6, 9, 6, 8)
                       }
                   }))
            {
                // A small cover with a long title has no room left for the author.
                bool author = book.Authors is not null && (width >= 80 || book.Title.Length <= 20);
                WrappedText(ui, "cover-title", Shorten(book.Title, author ? 40 : 48), CoverTitleFor(book.Title),
                    new DrawColor(0.98f, 0.96f, 0.92f));
                Spacer(ui, "cover-space");
                if (author)
                {
                    WrappedText(ui, "cover-author", Shorten(book.Authors!.Split(',')[0].Trim(), 22), CoverAuthor,
                        new DrawColor(0.95f, 0.92f, 0.86f, 0.85f));
                }
            }
        }
    }

    // A long word in a narrow cover would break mid-word, so a title with one gets a smaller size.
    private static TextStyle CoverTitleFor(string title)
    {
        int longest = title.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(word => word.Length).DefaultIfEmpty(0).Max();
        return longest switch
        {
            > 10 => CoverTitle with { Size = 9.5f },
            > 8 => CoverTitle with { Size = 10.5f },
            _ => CoverTitle
        };
    }

    private void DescribeMessage(UiBuilder ui, string heading, string body,
        params (string Action, string Label, LibraryIcon Icon, ButtonKind Kind)[] actions)
    {
        using (ui.OpenElement("message", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 14)
                   {
                       Width = ElementSize.Grow,
                       Sides = new ElementPadding(0, vertical ? 24 : 48, 0, 0),
                       AlignX = ElementAlign.Center
                   }
               }))
        {
            IconSlot(ui, "icon", LibraryIcon.Books, AccentBorder, 40);
            Text(ui, "heading", heading, Heading, Foreground);
            using (ui.OpenElement("body", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Grow with { Max = 420 } },
                       Text = new ElementText(body, Body, Muted, Wrap: true)
                   }))
            {
            }

            using (ui.OpenElement("actions", new ElementOptions
                   {
                       Layout = new ElementLayout(vertical && viewWidth < 420 ? ElementDirection.Column : ElementDirection.Row,
                           Gap: 10)
                       {
                           AlignX = ElementAlign.Center
                       }
                   }))
            {
                foreach ((string action, string label, LibraryIcon icon, ButtonKind kind) in actions)
                {
                    IconButton(ui, action, icon, label, action, kind, enabled: !IsWorking);
                }
            }
        }
    }

    // ---- Groups ----

    private static IEnumerable<(string Section, BookGroup[] Items)> Sections(IReadOnlyList<BookGroup> groups)
    {
        yield return ("", groups.Where(group => group.Key == "all").ToArray());
        foreach ((string prefix, string title) in new[]
                 {
                     ("manual:", "Your groups"), ("author:", "Authors"), ("publisher:", "Publishers")
                 })
        {
            BookGroup[] items = groups.Where(group => group.Key.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            if (items.Length > 0)
            {
                yield return (title, items);
            }
        }
    }

    private static LibraryIcon GroupIcon(string key) => key switch
    {
        "all" => LibraryIcon.Books,
        _ when key.StartsWith("manual:", StringComparison.Ordinal) => LibraryIcon.Tag,
        _ when key.StartsWith("author:", StringComparison.Ordinal) => LibraryIcon.Person,
        _ => LibraryIcon.Building
    };

    private static string GroupLabel(BookGroup group) => group.Key == "all" ? "All books" : group.Name;

    // ---- Building blocks ----

    private enum ButtonKind
    {
        Normal,
        Accent,
        Quiet,
        Danger
    }

    private void IconButton(UiBuilder ui, string id, LibraryIcon icon, string? label, string action, ButtonKind kind,
        bool enabled = true, bool grow = false)
    {
        float height = Control;
        DrawColor fill = kind switch
        {
            ButtonKind.Accent => AccentFill,
            ButtonKind.Danger => DangerSurface,
            ButtonKind.Quiet => new DrawColor(0, 0, 0, 0),
            _ => ButtonSurface
        };
        DrawColor edge = kind switch
        {
            ButtonKind.Accent => AccentBorder,
            ButtonKind.Danger => DangerBorder,
            _ => ControlBorder
        };
        DrawColor ink = enabled ? Foreground : Muted with { A = 0.6f };
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 7)
                   {
                       Width = grow ? ElementSize.Grow : label is null ? ElementSize.Fixed(height) : ElementSize.Fit,
                       Height = ElementSize.Fixed(height),
                       Sides = label is null ? null : new ElementPadding(11, 0, 13, 0),
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center
                   },
                   Background = new ElementBackground(enabled ? fill : fill with { A = fill.A * 0.5f }, 7),
                   Border = kind == ButtonKind.Quiet ? null : new ElementBorder(enabled ? edge : edge with { A = 0.4f }, 1, 7),
                   Interaction = enabled ? new ElementInteraction(action, 7) : null
               }))
        {
            IconSlot(ui, "icon", icon, ink, 16);
            if (label is not null)
            {
                Text(ui, "label", label, LibraryTheme.Button, ink);
            }
        }
    }

    private static void IconSlot(UiBuilder ui, string id, LibraryIcon icon, DrawColor color, float size)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(size), Height = ElementSize.Fixed(size) },
                   PaintAspects = [new LibraryIconAspect(icon, color)]
               }))
        {
        }
    }

    private static void Text(UiBuilder ui, string id, string content, TextStyle style, DrawColor color)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fit },
                   Text = new ElementText(content, style, color)
               }))
        {
        }
    }

    private static void WrappedText(UiBuilder ui, string id, string content, TextStyle style, DrawColor color)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Grow },
                   Text = new ElementText(content, style, color, Wrap: true)
               }))
        {
        }
    }

    private static void Spacer(UiBuilder ui, string id)
    {
        using (ui.OpenElement(id, new ElementOptions
               {
                   Layout = new ElementLayout { Width = ElementSize.Fixed(0), Height = ElementSize.Grow }
               }))
        {
        }
    }

    private static string FormatBytes(long bytes) => bytes >= 1024 * 1024
        ? $"{bytes / (1024d * 1024):F1} MB"
        : $"{bytes / 1024d:F0} KB";
}
