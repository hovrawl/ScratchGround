using Scratch.Library.Models;
using ScratchGround;
using static Scratch.Library.LibraryTheme;

namespace Scratch.Library;

// What floats over the library: notices at the top right (they never move the layout), the loader while blocking
// work runs, and the dialogs. All go last, so they draw on top.
public sealed partial class LibraryScene
{
    private void DescribeOverlays(UiBuilder ui, UiViewport viewport)
    {
        if (notices.Count > 0)
        {
            DescribeNotices(ui);
        }

        if (dialog != DialogKind.None && books.FirstOrDefault(book => book.Key == dialogBookKey) is { } book)
        {
            DescribeDialog(ui, book, viewport.IsKnown ? viewport.BottomInset : 0);
        }

        if (busyMessage is not null)
        {
            DescribeLoader(ui, busyMessage);
        }
    }

    private void DescribeNotices(UiBuilder ui)
    {
        float width = MathF.Min(340f, MathF.Max(160f, viewWidth - 24f));
        float top = Control + 20f + 8f;
        using (ui.OpenElement("notices", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column, Gap: 6)
                   {
                       Width = ElementSize.Fixed(width),
                       Height = ElementSize.Fit
                   },
                   Floating = new ElementFloating(FloatingAttach.Root, ElementAnchor.RightTop, ElementAnchor.RightTop,
                       OffsetX: -12f, OffsetY: top, ZIndex: 90, CapturesPointer: false)
               }))
        {
            foreach (Notice notice in notices)
            {
                float alpha = NoticeAlpha(notice);
                DrawColor fill = notice.IsError ? DangerSurface : ChromeSurface;
                DrawColor edge = notice.IsError ? DangerBorder : ControlBorder;
                using (ui.OpenElement($"notice-{notice.Id}", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column)
                           {
                               Sides = new ElementPadding(12, 10, 12, 10),
                               Width = ElementSize.Grow,
                               Height = ElementSize.Fit
                           },
                           Background = new ElementBackground(fill with { A = alpha }, 8),
                           Border = new ElementBorder(edge with { A = alpha }, 1, 8),
                           Interaction = new ElementInteraction(NoticeDismissAction + notice.Id, 8)
                       }))
                {
                    using (ui.OpenElement("text", new ElementOptions
                           {
                               Layout = new ElementLayout { Width = ElementSize.Grow, Height = ElementSize.Fit },
                               Text = new ElementText(notice.Text, Body, Foreground with { A = alpha }, Wrap: true)
                           }))
                    {
                    }
                }
            }
        }
    }

    private void DescribeLoader(UiBuilder ui, string message)
    {
        float width = MathF.Min(360f, MathF.Max(180f, viewWidth - 48f));
        using (ui.OpenElement("loader", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center
                   },
                   Background = new ElementBackground(Scrim),
                   Floating = new ElementFloating(FloatingAttach.Root, ZIndex: 100, CapturesPointer: true)
               }))
        {
            using (ui.OpenElement("card", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 14)
                       {
                           Width = ElementSize.Fixed(width),
                           AlignX = ElementAlign.Center
                       },
                       Background = new ElementBackground(PanelSurface, 10),
                       Border = new ElementBorder(ControlBorder, 1, 10)
                   }))
            {
                using (ui.OpenElement("spinner", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Fixed(28), Height = ElementSize.Fixed(28) },
                           PaintAspects = [Spinner]
                       }))
                {
                }

                using (ui.OpenElement("text", new ElementOptions
                       {
                           Layout = new ElementLayout { Width = ElementSize.Fit },
                           Text = new ElementText(message, Body, Foreground, Wrap: true)
                       }))
                {
                }
            }
        }
    }

    private void DescribeDialog(UiBuilder ui, Book book, float bottomInset)
    {
        float width = MathF.Min(440f, viewWidth - 32f);
        bool group = dialog == DialogKind.Group;
        bool remove = dialog == DialogKind.Remove;
        using (ui.OpenElement("dialog", new ElementOptions
               {
                   // Centred in what the on-screen keyboard leaves, so the field stays in sight while typing.
                   Layout = new ElementLayout(ElementDirection.Column)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Grow,
                       Sides = new ElementPadding(16, 16, 16, 16 + bottomInset),
                       AlignX = ElementAlign.Center,
                       AlignY = ElementAlign.Center
                   },
                   Background = new ElementBackground(Scrim),
                   Floating = new ElementFloating(FloatingAttach.Root, ZIndex: 95, CapturesPointer: true)
               }))
        {
            using (ui.OpenElement("card", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 14)
                       {
                           Width = ElementSize.Fixed(width)
                       },
                       Background = new ElementBackground(PanelSurface, 12),
                       Border = new ElementBorder(ControlBorder, 1, 12)
                   }))
            {
                if (dialog == DialogKind.Remove)
                {
                    bool sample = SampleBooks.IsSample(book);
                    WrappedText(ui, "heading", $"Remove “{Shorten(book.Title, 60)}”?", Heading, Foreground);
                    WrappedText(ui, "body", sample
                            ? "It's a sample book, so only its place on the shelf goes."
                            : book.Downloaded
                                ? "This deletes its license, the downloaded EPUB and its cover from this device. Add the license again to get it back."
                                : "This deletes its license from this device. Add the license again to get it back.",
                        Body, Muted);
                }
                else
                {
                    WrappedText(ui, "heading",
                        group ? $"Group for “{Shorten(book.Title, 60)}”" : "Unlock and save as EPUB", Heading, Foreground);
                    if (!group)
                    {
                        WrappedText(ui, "hint", "Hint: " + Shorten(
                            string.IsNullOrWhiteSpace(book.PassphraseHint) ? "none given." : book.PassphraseHint, 180),
                            Caption, Muted);
                    }

                    DescribeField(ui, group ? "Group name" : "Passphrase", mask: !group);
                    if (group)
                    {
                        string[] existing = books.Select(item => item.ManualGroup)
                            .Where(name => !string.IsNullOrWhiteSpace(name) && name != book.ManualGroup)
                            .Select(name => name!.Trim())
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Order(StringComparer.OrdinalIgnoreCase)
                            .Take(4)
                            .ToArray();
                        if (existing.Length > 0)
                        {
                            using (ui.OpenElement("picks", new ElementOptions
                                   {
                                       Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                                       {
                                           Width = ElementSize.Grow,
                                           AlignY = ElementAlign.Center
                                       }
                                   }))
                            {
                                Text(ui, "or", "Or:", Caption, Muted);
                                foreach (string name in existing)
                                {
                                    using (ui.OpenElement("pick-" + name, new ElementOptions
                                           {
                                               Layout = new ElementLayout(ElementDirection.Row)
                                               {
                                                   Width = ElementSize.Fit with { Shrink = true },
                                                   Height = ElementSize.Fixed(Control - 4),
                                                   Sides = new ElementPadding(12, 0, 12, 0),
                                                   AlignY = ElementAlign.Center
                                               },
                                               Background = new ElementBackground(ButtonSurface, (Control - 4) / 2),
                                               Border = new ElementBorder(ControlBorder, 1, (Control - 4) / 2),
                                               Interaction = new ElementInteraction("dialog-pick:" + name, (Control - 4) / 2)
                                           }))
                                    {
                                        Text(ui, "label", Shorten(name, 18), Caption, Foreground);
                                    }
                                }
                            }
                        }
                    }
                    else
                    {
                        WrappedText(ui, "note", "The passphrase isn't saved. You choose where the EPUB goes.", Caption, Muted);
                    }
                }

                using (ui.OpenElement("buttons", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Gap: 8)
                           {
                               Width = ElementSize.Grow,
                               Sides = new ElementPadding(0, 6, 0, 0),
                               AlignY = ElementAlign.Center
                           }
                       }))
                {
                    if (group && book.ManualGroup is not null)
                    {
                        IconButton(ui, "remove", LibraryIcon.Trash, viewWidth >= 400 ? "Remove" : null,
                            "dialog-remove-group", ButtonKind.Quiet);
                    }

                    using (ui.OpenElement("space", new ElementOptions { Layout = new ElementLayout { Width = ElementSize.Grow } }))
                    {
                    }

                    IconButton(ui, "cancel", LibraryIcon.Close, "Cancel", "dialog-cancel", ButtonKind.Normal);
                    if (remove)
                    {
                        IconButton(ui, "save", LibraryIcon.Trash, "Remove", "dialog-save", ButtonKind.Danger);
                    }
                    else
                    {
                        IconButton(ui, "save", LibraryIcon.Check, group ? "Save" : "Unlock and save", "dialog-save",
                            ButtonKind.Accent);
                    }
                }
            }
        }
    }

    private void DescribeField(UiBuilder ui, string placeholder, bool mask)
    {
        string value = field.ToString();
        if (mask)
        {
            value = new string('●', Math.Min(value.Length, 32));
        }
        else if (value.Length > 36)
        {
            value = "…" + value[^35..];
        }

        using (ui.OpenElement("field", new ElementOptions
               {
                   Layout = new ElementLayout(ElementDirection.Row, Gap: 1)
                   {
                       Width = ElementSize.Grow,
                       Height = ElementSize.Fixed(44),
                       Sides = new ElementPadding(12, 0, 12, 0),
                       AlignY = ElementAlign.Center
                   },
                   Background = new ElementBackground(InputSurface, 8),
                   Border = new ElementBorder(AccentBorder, 1, 8)
               }))
        {
            if (value.Length > 0)
            {
                Text(ui, "value", value, Field, Foreground);
            }

            using (ui.OpenElement("caret", new ElementOptions
                   {
                       Layout = new ElementLayout { Width = ElementSize.Fixed(2), Height = ElementSize.Fixed(20) },
                       Background = new ElementBackground(caretOn ? Foreground : Foreground with { A = 0 })
                   }))
            {
            }

            if (value.Length == 0)
            {
                Text(ui, "placeholder", " " + placeholder, Field, Muted);
            }
        }
    }
}
