using ScratchGround;
using ScratchGround.Designer.Persistence;
using ScratchGround.Designer.Shell;

namespace ScratchGround.Designer;

// The welcome screen: ways to start, and the projects opened before. Its two cards sit side by side in the middle of a
// wide page and stack in portrait, and the page scrolls when they're taller than it.
internal sealed partial class DesignerScene
{
    private const string WelcomeId = "welcome-screen";
    private const float WelcomeWidth = 860;
    private const float WelcomeRowHeight = 40;
    private const float WelcomeRowRadius = 7;

    private readonly ScrollArea welcomeScroll = new(ElementAddress.Root("designer-shell").Child(WelcomeId));

    private void DescribeWelcomeScreen(UiBuilder ui)
    {
        using (ui.OpenElement(WelcomeId, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Column, Padding: IsNarrowShell ? 14 : 24)
            {
                Width = ElementSize.Grow,
                Height = ElementSize.Grow,
                AlignX = ElementAlign.Center
            },
            Background = new ElementBackground(ViewportSurface, 8),
            Border = new ElementBorder(PanelBorder, 1, 8),
            Clip = welcomeScroll.Clip(horizontal: false)
        }))
        {
            // The room above grows with the page, so the cards sit a little above the middle.
            DescribeWelcomeSpacer(ui, "welcome-above", 1);
            using (ui.OpenElement("welcome-content", new ElementOptions
            {
                Layout = new ElementLayout(ElementDirection.Column, Gap: IsNarrowShell ? 12 : 18)
                {
                    Width = ElementSize.Grow with { Max = WelcomeWidth },
                    Height = ElementSize.Fit
                }
            }))
            {
                using (ui.OpenElement("welcome-title", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText("What are you making?", WelcomeTitleStyle, Foreground)
                })) { }

                using (ui.OpenElement("welcome-columns", new ElementOptions
                {
                    Layout = new ElementLayout(portraitShell ? ElementDirection.Column : ElementDirection.Row, Gap: IsNarrowShell ? 12 : 18)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fit
                    }
                }))
                {
                    DescribeWelcomeStart(ui);
                    DescribeWelcomeRecent(ui);
                }
            }

            DescribeWelcomeSpacer(ui, "welcome-below", 2);
        }
    }

    // A wide page leaves a third of its spare room above the cards and two thirds below; portrait starts at the top.
    private void DescribeWelcomeSpacer(UiBuilder ui, string id, int parts)
    {
        for (int i = 0; i < parts && !portraitShell; i++)
        {
            using (ui.OpenElement($"{id}-{i}", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Fixed(1), Height = ElementSize.Grow with { Shrink = true } }
            })) { }
        }
    }

    private UiBuilder.ElementScope OpenWelcomeCard(UiBuilder ui, string id) => ui.OpenElement(id, new ElementOptions
    {
        Layout = new ElementLayout(ElementDirection.Column, Padding: 16, Gap: 8)
        {
            Width = ElementSize.Grow with { Shrink = true },
            Height = portraitShell ? ElementSize.Fit : ElementSize.Grow
        },
        Background = new ElementBackground(PanelSurface, 8),
        Border = new ElementBorder(PanelBorder, 1, 8)
    });

    private void DescribeWelcomeStart(UiBuilder ui)
    {
        using (OpenWelcomeCard(ui, "welcome-actions-card"))
        {
            DescribeHeading(ui, "welcome-start-hdr", "START");
            if (openProjectActions.Count == 0)
            {
                DescribeWelcomeRow(ui, "w-open-proj", DesignerIcon.Folder, "Open a project", "project-open", ".csproj", primary: true);
            }

            for (int i = 0; i < openProjectActions.Count; i++)
            {
                DesignerShellAction open = openProjectActions[i];
                DescribeWelcomeRow(ui, $"w-open-proj-{i}", open.Icon ?? DesignerIcon.Folder, open.Label, open.Action, primary: i == 0);
            }

            DescribeWelcomeRow(ui, "w-open-scene", DesignerIcon.Source, "Open a scene", "file-open", ".sgscene.json");
            DescribeWelcomeRow(ui, "w-new-blank", DesignerIcon.Plus, "Start blank", "welcome-new-blank");
            DescribeWelcomeRow(ui, "w-open-sample", DesignerIcon.Widgets, "Look at the sample", "welcome-open-sample");
        }
    }

    private void DescribeWelcomeRow(UiBuilder ui, string id, DesignerIcon icon, string label, string action, string? detail = null,
        bool primary = false)
    {
        DrawColor fill = primary ? AccentFill : ButtonSurface, edge = primary ? AccentBorder : ControlBorder;
        using (ui.OpenElement(id, new ElementOptions
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 10, Gap: 10)
            {
                Sides = new ElementPadding(12, 10, 12, 10),
                Width = ElementSize.Grow,
                Height = ElementSize.Fixed(WelcomeRowHeight),
                AlignY = ElementAlign.Center
            },
            Background = new ElementBackground(fill, WelcomeRowRadius),
            Border = new ElementBorder(edge, 1, WelcomeRowRadius),
            Interaction = new ElementInteraction(action, WelcomeRowRadius),
            PaintAspects = ButtonAspects(TextButtonName, fill, edge, WelcomeRowHeight, WelcomeRowRadius)
        }))
        {
            DrawColor ink = theme.On(fill);
            DescribeIconSlot(ui, icon, ink);
            using (ui.OpenElement("lbl", new ElementOptions
            {
                Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                Text = new ElementText(label, WelcomeRowStyle, ink)
            })) { }

            if (detail is not null)
            {
                using (ui.OpenElement("detail", new ElementOptions
                {
                    Layout = new ElementLayout { Width = ElementSize.Fit with { Shrink = true }, Height = ElementSize.Fit },
                    Text = new ElementText(detail, CaptionStyle, primary ? ink : Muted)
                })) { }
            }
        }
    }

    private void DescribeWelcomeRecent(UiBuilder ui)
    {
        using (OpenWelcomeCard(ui, "welcome-recent-card"))
        {
            DescribeHeading(ui, "welcome-recent-hdr", "RECENT");
            if (recentProjects.Count == 0)
            {
                DescribeNote(ui, "welcome-recent-empty", "Projects you open show here.");
                return;
            }

            for (int i = 0; i < recentProjects.Count; i++)
            {
                RecentProjectEntry entry = recentProjects[i];
                using (ui.OpenElement($"welcome-recent-row-{i}", new ElementOptions
                {
                    Layout = new ElementLayout(ElementDirection.Row, Gap: 4)
                    {
                        Width = ElementSize.Grow,
                        Height = ElementSize.Fixed(WelcomeRowHeight + 4),
                        AlignY = ElementAlign.Center
                    }
                }))
                {
                    using (ui.OpenElement($"welcome-recent-open-{i}", new ElementOptions
                    {
                        Layout = new ElementLayout(ElementDirection.Column, Padding: 6, Gap: 1)
                        {
                            Width = ElementSize.Grow with { Shrink = true },
                            Height = ElementSize.Grow,
                            AlignY = ElementAlign.Center
                        },
                        Background = new ElementBackground(ButtonSurface, WelcomeRowRadius),
                        Border = new ElementBorder(ControlBorder, 1, WelcomeRowRadius),
                        Interaction = new ElementInteraction($"recent-open:{i}", WelcomeRowRadius),
                        PaintAspects = ButtonAspects(TextButtonName, ButtonSurface, ControlBorder, WelcomeRowHeight + 4, WelcomeRowRadius)
                    }))
                    {
                        using (ui.OpenElement("name", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                            Text = new ElementText(entry.Name, WelcomeRowStyle, Foreground)
                        })) { }

                        using (ui.OpenElement("path", new ElementOptions
                        {
                            Layout = new ElementLayout { Width = ElementSize.Grow with { Shrink = true }, Height = ElementSize.Fit },
                            Text = new ElementText(entry.ProjectPath, CaptionStyle, Muted)
                        })) { }
                    }

                    DescribeIconButton(ui, $"welcome-recent-rm-{i}", DesignerIcon.Close, "Remove from recent projects",
                        $"recent-remove:{i}", quiet: true);
                }
            }
        }
    }

    private static readonly TextStyle WelcomeTitleStyle = new("Segoe UI", 20, 600);
    private static readonly TextStyle WelcomeRowStyle = new("Segoe UI", 13, 600);
}
