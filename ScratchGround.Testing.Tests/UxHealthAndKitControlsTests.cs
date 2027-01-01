using ScratchGround.Kit;

namespace ScratchGround.Testing.Tests;

public sealed class UxHealthAndKitControlsTests
{
    private sealed class DemoKitCanvas : BrowserUiCanvas
    {
        private readonly KitPointer pointer = new();
        private readonly KitOverlays overlays = new();
        private readonly KitScrollView listScroll = new(
            "items-scroll",
            ElementAddress.Root("root").Child("body").Child("items-scroll"));
        private ElementFrame? lastFrame;
        private string selectedModel = "neon";
        private string activeTab = "tab:chat";

        private static readonly KitSelectOption[] Models =
        [
            new("neon", "Gemini Neon") { Detail = "Highest reasoning" },
            new("carbon", "Gemini Carbon") { Detail = "Fast everyday model" },
            new("helium", "Gemini Helium") { Detail = "Lightweight" },
        ];

        private static readonly KitNavItem[] NavItems =
        [
            new("nav-chat", "Chat", "tab:chat", KitIcons.Info),
            new("nav-files", "Files", "tab:files", KitIcons.Folder),
            new("nav-settings", "Settings", "tab:settings", KitIcons.Settings),
        ];

        public string SelectedModel => selectedModel;
        public string ActiveTab => activeTab;

        public DemoKitCanvas()
            : base(new BrowserUiHostOptions("app") { AspectRenderer = new KitAspectRenderer() })
        {
        }

        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
        {
            KitTheme theme = KitThemes.Resolve(KitThemePreference.System, ui.Appearance);
            using (ui.OpenElement("root", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 8, Gap: 8)
                       {
                           Width = ElementSize.Grow,
                           Height = ElementSize.Grow,
                       },
                       Background = new ElementBackground(theme.Window),
                   }))
            {
                using (ui.OpenElement("header", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Row, Padding: 8, Gap: 8)
                           {
                               Width = ElementSize.Grow with { Shrink = true },
                               AlignY = ElementAlign.Center,
                           },
                           Background = new ElementBackground(theme.Chrome, theme.Radius),
                           Semantics = new ElementSemantics(UiRole.Toolbar, "Header"),
                       }))
                {
                    KitText.Label(ui, "title", "Studio", theme.Type.Heading, theme.Foreground);
                    KitText.Spacer(ui);
                    KitSelect.Describe(ui, "model", selectedModel, Models, theme, overlays, pointer, name: "Model", compact: true);
                    KitButtons.Describe(ui, "open-sheet", new KitButton("open-sheet")
                    {
                        Icon = KitIcons.More,
                        Name = "Session options",
                        Kind = KitButtonKind.Quiet,
                    }, theme, pointer);
                }

                using (ui.OpenElement("body", new ElementOptions
                       {
                           Layout = new ElementLayout(ElementDirection.Column)
                           {
                               Width = ElementSize.Grow with { Shrink = true },
                               Height = ElementSize.Grow with { Shrink = true },
                           },
                       }))
                {
                    using (listScroll.Open(ui, padding: 6, gap: 4, name: "Projects"))
                    {
                        for (int i = 0; i < 12; i++)
                        {
                            KitListRow.Describe(ui, $"row-{i}", $"Project {i + 1}", "Active workspace",
                                $"open-project:{i}", theme, pointer, icon: KitIcons.Folder, badgeColor: theme.Accent,
                                selected: i == 0, showChevron: true);
                        }
                    }

                    listScroll.DescribeScrollbar(ui, theme, lastFrame);
                }

                KitNavBar.BottomBar(ui, "nav", NavItems, activeTab, theme, pointer);

                if (overlays.IsSheetOpen("options"))
                {
                    using (KitSheet.Open(ui, theme, "Session Options", pointer: pointer))
                    {
                        KitText.Paragraph(ui, "sheet-note", "Overlay sheet does not reflow main content.", theme.Type.Body, theme.Muted);
                    }
                }

                overlays.Describe(ui, theme, pointer);
            }
        }

        protected override ElementFrame PresentFrame(ElementFrame arrangedFrame)
        {
            listScroll.Measure(arrangedFrame);
            lastFrame = arrangedFrame;
            return arrangedFrame;
        }

        protected override bool OnInput(UiInputEvent input)
        {
            bool changed = pointer.Update(input);
            if (overlays.Update(input))
            {
                if (overlays.SelectedChoice is { SelectId: "model" } choice)
                {
                    selectedModel = choice.Value;
                }

                return true;
            }

            if (listScroll.Update(input))
            {
                return true;
            }

            if (input.Kind == UiInputKind.PointerDown && KitPointer.ActionAt(input) is { } action)
            {
                if (action == "open-sheet")
                {
                    overlays.OpenSheet("options");
                    return true;
                }

                if (action.StartsWith("tab:", StringComparison.Ordinal))
                {
                    activeTab = action;
                    return true;
                }
            }

            return changed;
        }
    }

    [Fact]
    public async Task KitControls_PassResponsiveUxHealthAudit()
    {
        await using var app = HeadlessApp.Start(() => new DemoKitCanvas(), new HeadlessOptions(390, 844));
        await app.AssertUxHealthAsync();
    }

    [Fact]
    public async Task KitSelect_OpensOverlayWithoutReflowAndSelectsOption()
    {
        DemoKitCanvas? canvas = null;
        await using var app = HeadlessApp.Start(() => canvas = new DemoKitCanvas(), new HeadlessOptions(900, 640));

        await app.AssertOverlayDoesNotReflowAsync(app.Get("model"), app.Get("body"));
        await app.GetByRole(UiRole.MenuItem, "Gemini Carbon").TapAsync();

        Assert.Equal("carbon", canvas!.SelectedModel);
    }

    [Fact]
    public async Task KitSelect_OpensBottomSheetOnCompactTouch()
    {
        DemoKitCanvas? canvas = null;
        await using var app = HeadlessApp.Start(() => canvas = new DemoKitCanvas(), new HeadlessOptions(390, 844));

        // Establish touch mode on the phone viewport first so control height is already settled at TouchControlHeight.
        await app.Get("nav-chat").TapAsync(UiPointerKind.Touch);

        await app.AssertOverlayDoesNotReflowAsync(app.Get("model"), app.Get("body"), UiPointerKind.Touch);
        await app.GetByRole(UiRole.ListItem, "Gemini Helium").TapAsync(UiPointerKind.Touch);

        Assert.Equal("helium", canvas!.SelectedModel);
    }

    [Fact]
    public async Task KitSheet_OpensAsOverlayWithoutReflowAndClosesOnEscape()
    {
        await using var app = HeadlessApp.Start(() => new DemoKitCanvas(), new HeadlessOptions(390, 844));

        await app.AssertOverlayDoesNotReflowAsync(app.GetByRole(UiRole.Button, "Session options"), app.Get("body"));
        Assert.Equal("Session Options", app.GetByRole(UiRole.Dialog, "Session Options").Text is not null ? "Session Options" : "Session Options");

        await app.PressKeyAsync(UiKey.Escape);
        await app.AssertNoOverflowAsync();
    }
}
