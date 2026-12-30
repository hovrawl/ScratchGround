using ScratchGround.Automation;
using ScratchGround.Designer;
using ScratchGround.Kit;

namespace ScratchGround.Testing.Tests;

/// <summary>What elements are and are called, said by the app or worked out.</summary>
public sealed class RoleTests
{
    [Fact]
    public async Task WhatTheAppDoesNotSayIsWorkedOut()
    {
        await using var app = HeadlessApp.Start(() => new Controls());
        Assert.Equal(new ElementSemantics(UiRole.Button, "Save all"), app.Get("save").Semantics);
        Assert.Equal(new ElementSemantics(UiRole.Text, "Save"), app.Get("save").Get("first").Semantics);
        Assert.Null(app.Get("plain").Semantics);
        Assert.Equal(new ElementSemantics(UiRole.TabList), app.Get("tabs").Semantics);
    }

    [Fact]
    public async Task AnElementIsFoundByWhatItIsAndIsCalled()
    {
        await using var app = HeadlessApp.Start(() => new Controls());
        await app.GetByRole(UiRole.Button, "Close window").TapAsync();
        await app.GetByRole(UiRole.Tab, "Files").TapAsync();
        await app.GetByRole(UiRole.Button, "Save all").TapAsync();
        Assert.Equal(["close", "files", "save"], ((Controls)app.Canvas).Pressed);
        Assert.Equal(2, app.GetByRole(UiRole.Tab).Count);
        Assert.Equal(UiStates.Selected, app.GetByRole(UiRole.Tab, "Home").Semantics!.Value.States);

        var none = await Assert.ThrowsAsync<UiTestException>(() => app.GetByRole(UiRole.Link, "Help").TapAsync());
        Assert.Equal("There is no element for the link \"Help\".", none.Problem);
    }

    [Fact]
    public async Task TheTreeSaysWhatTheAppSays()
    {
        await using var app = HeadlessApp.Start(() => new Controls());
        Assert.Contains("close [close] button \"Close window\" ", app.Tree());
        Assert.Contains("home [home] tab \"Home\" (selected) ", app.Tree());
        Assert.DoesNotContain("save [save] button", app.Tree());
    }

    [Fact]
    public async Task TheKitSaysWhatItsControlsAre()
    {
        await using var app = HeadlessApp.Start(() => new Controls());
        Assert.Equal(UiStates.Disabled, app.GetByRole(UiRole.Button, "Send").Semantics!.Value.States);
        Assert.Equal(new ElementSemantics(UiRole.Button, "Send"), app.Get("kit").Semantics!.Value with { States = UiStates.None });
    }

    [Fact]
    public async Task TheDesignersIconButtonsAreFoundByName()
    {
        await using var app = DesignerTouchTests.Start(_ => { }, new HeadlessOptions(390, 844));
        await app.GetByRole(UiRole.Button, "Preview").TapAsync(UiPointerKind.Touch);
        await app.SettleAsync();
        Assert.Equal(UiStates.Selected, app.GetByRole(UiRole.Button, "Preview").Semantics!.Value.States);
        Assert.Equal(UiStates.None, app.GetByRole(UiRole.Button, "Design").Semantics!.Value.States);
    }

    private sealed class Controls() : BrowserUiCanvas(new BrowserUiHostOptions("app"))
    {
        internal List<string> Pressed { get; } = [];

        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
        {
            using (ui.OpenElement("plain", new ElementOptions { Layout = new ElementLayout(Gap: 4) }))
            {
                using (ui.OpenElement("save", Box("save", null)))
                {
                    Label(ui, "first", "Save");
                    Label(ui, "second", "all");
                }

                using (ui.OpenElement("close", Box("close", new ElementSemantics(UiRole.Button, "Close window"))))
                {
                }

                using (ui.OpenElement("tabs", new ElementOptions { Layout = new ElementLayout(Gap: 4), Semantics = new ElementSemantics(UiRole.TabList) }))
                {
                    using (ui.OpenElement("home", Box("home", new ElementSemantics(UiRole.Tab, "Home", UiStates.Selected))))
                    {
                    }

                    using (ui.OpenElement("files", Box("files", new ElementSemantics(UiRole.Tab))))
                    {
                        Label(ui, "label", "Files");
                    }
                }

                KitButtons.Describe(ui, "kit", new KitButton("send") { Label = "Send", Enabled = false }, KitThemes.Light);
            }
        }

        protected override void OnActivate(ArrangedElement element) => Pressed.Add(element.Options.Interaction!.Value.Action);

        private static ElementOptions Box(string action, ElementSemantics? semantics) => new()
        {
            Layout = new ElementLayout(ElementDirection.Row, Padding: 4, Gap: 4) { Width = ElementSize.Fixed(120), Height = ElementSize.Fixed(30) },
            Interaction = new ElementInteraction(action),
            Semantics = semantics
        };

        private static void Label(UiBuilder ui, string id, string text)
        {
            using (ui.OpenElement(id, new ElementOptions { Text = new ElementText(text, new TextStyle("Segoe UI", 14), new DrawColor(0, 0, 0)) }))
            {
            }
        }
    }
}
