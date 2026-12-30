namespace ScratchGround.Testing.Tests;

/// <summary>What the driver promises, on scenes made to test it.</summary>
public sealed class DriverTests
{
    [Fact]
    public async Task AFailureSaysWhatCoversTheElementAndHowTheTestGotThere()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas { Layer = true });
        var covered = await Assert.ThrowsAsync<HeadlessAppException>(() => app.Get("save").TapAsync());
        Assert.StartsWith("'save' can't be reached: root/layer covers it.", covered.Message);
        Assert.Contains("Steps:\n  start at 1280x800\n  tap 'save'", covered.Message);
        Assert.Contains("On screen:\n", covered.Message);
        Assert.Empty(scene.Activated);
    }

    [Fact]
    public async Task ACornerThatShowsIsEnoughToTap()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas { Layer = true, LayerWidth = 60 });
        await app.Get("save").TapAsync();
        Assert.Equal(["save"], scene.Activated);
    }

    [Fact]
    public async Task AMissingOrRepeatedElementIsNamed()
    {
        await using var app = HeadlessApp.Start(() => new TestCanvas());
        Assert.False(app.Get("nothing").Exists);
        Assert.StartsWith("There is no element for 'nothing'.",
            Assert.Throws<HeadlessAppException>(() => app.Get("nothing").Bounds).Message);

        Assert.Equal(2, app.Get("remove").Count);
        Assert.StartsWith("2 elements match 'remove': root/first/remove, root/second/remove.",
            (await Assert.ThrowsAsync<HeadlessAppException>(() => app.Get("remove").TapAsync())).Message);
        await app.Get("second").Get("remove").TapAsync();
        await app.Get("remove").Nth(0).TapAsync();
        await app.Get(ElementAddress.Root("root").Child("first").Child("remove")).TapAsync();
        Assert.StartsWith("There is no element for 'missing'.",
            Assert.Throws<HeadlessAppException>(() => app.Get("missing").Get("remove").Text).Message);
    }

    [Fact]
    public async Task TextWithNothingToPressIsNotTappable()
    {
        await using var app = HeadlessApp.Start(() => new TestCanvas());
        Assert.StartsWith("the text \"A heading\" isn't interactive",
            (await Assert.ThrowsAsync<HeadlessAppException>(() => app.GetByText("A heading").TapAsync())).Message);
    }

    [Fact]
    public async Task AnExceptionInTheAppFailsTheStepThatCausedIt()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas { OnTap = _ => throw new InvalidOperationException("no such file") });
        var thrown = await Assert.ThrowsAsync<HeadlessAppException>(() => app.Get("save").TapAsync());
        Assert.StartsWith("The app threw and stopped: no such file", thrown.Message);
        Assert.IsType<InvalidOperationException>(thrown.InnerException);
    }

    [Fact]
    public async Task WorkTheAppAwaitsComesBackOnTheTestsStepsAndNotInBetween()
    {
        var reply = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas
        {
            OnTap = async _ =>
            {
                scene.Heading = "Saving";
                scene.Heading = await reply.Task;
                scene.Redraw();
            }
        });
        await app.Get("save").TapAsync();
        Assert.Equal("Saving", app.Get("heading").Text);

        _ = Task.Run(async () =>
        {
            await Task.Delay(30);
            reply.SetResult("Saved");
        });
        await app.WaitForAsync(() => app.Get("heading").Text == "Saved");

        var late = await Assert.ThrowsAsync<HeadlessAppException>(() =>
            app.WaitForAsync(() => scene.Heading == "Never", TimeSpan.FromMilliseconds(20)));
        Assert.StartsWith("Waited 0.02 s for () => scene.Heading == \"Never\".", late.Message);
    }

    [Fact]
    public async Task ATapSendsTheEventsABrowserDoesInItsOrder()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas());
        await app.Get("save").TapAsync();
        Assert.Equal("PointerMoved PointerDown PointerUp activate:save", scene.Log());
        await app.Get("save").TapAsync(UiPointerKind.Touch);
        Assert.Equal("PointerDown PointerUp activate:save PointerLeft", scene.Log());
        await app.Get("save").TapAsync(button: UiPointerButton.Secondary);
        Assert.Equal("PointerMoved PointerDown PointerUp", scene.Log());
        await app.TypeAsync("a");
        Assert.Equal("KeyDown Text KeyUp", scene.Log());
        await app.LoseFocusAsync();
        Assert.Equal("FocusLost", scene.Log());
    }

    [Fact]
    public async Task ReleasingSomewhereElseActivatesNothing()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas());
        await app.Get("save").DragToAsync(app.Get("heading"));
        Assert.Empty(scene.Activated);
    }

    [Fact]
    public async Task ASystemGestureCancelsThePress()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas());
        DrawRect save = app.Get("save").Bounds;
        await app.PointerDownAsync(save.X + 5, save.Y + 5);
        await app.PointerCancelAsync();
        Assert.Equal("PointerDown PointerCaptureLost", scene.Log());
        Assert.Empty(scene.Activated);
    }

    [Theory]
    [InlineData(2f)]
    [InlineData(0.5f)]
    public async Task TwoFingersPinchAsOneGestureAndReachTheScaleAskedFor(float scale)
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas());
        await app.PinchAtAsync(400, 400, scale);
        Assert.Equal(scale, scene.Pinched, 0.001f);
        Assert.Equal(1, scene.PinchesStarted);
        Assert.DoesNotContain("PointerUp", scene.Log());
    }

    [Fact]
    public async Task WithMultiTouchEachFingerIsItsOwnPointer()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas(multiTouch: true));
        DrawRect save = app.Get("save").Bounds;
        await app.PointerDownAsync(save.X + 5, save.Y + 5, pointerId: 7);
        await app.PointerDownAsync(600, 600, pointerId: 8);
        await app.PointerMoveAsync(620, 600, pointerId: 8);
        await app.PointerUpAsync(620, 600, pointerId: 8);
        await app.PointerUpAsync(save.X + 5, save.Y + 5, pointerId: 7);
        Assert.Equal([7, 8, 8, 8, 7], scene.PointerIds);
        Assert.Equal(["save"], scene.Activated);
        Assert.Equal(0, scene.PinchesStarted);
    }

    [Theory]
    [InlineData(120, false)]
    [InlineData(-120, false)]
    [InlineData(120, true)]
    public async Task AWheelNotchArrivesAsOneNotch(int delta, bool horizontal)
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas());
        await app.WheelAtAsync(100, 100, delta, horizontal);
        Assert.Equal((delta, horizontal), Assert.Single(scene.Wheels));
    }

    [Fact]
    public async Task TheCaretBlinksOnTheTestsClockWhileAnEditorHasFocus()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas { Editing = true });
        await app.Get("save").TapAsync();
        scene.Log();
        await app.AdvanceAsync(2.2);
        Assert.Equal("CaretBlink CaretBlink CaretBlink CaretBlink", scene.Log());
        await app.LoseFocusAsync();
        scene.Log();
        await app.AdvanceAsync(5);
        Assert.Equal("", scene.Log());
    }

    [Fact]
    public async Task HeldKeysRepeat()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas());
        await app.PressKeyAsync(UiKey.Right, holdSeconds: 0.7);
        string[] log = scene.Log().Split(' ');
        Assert.InRange(log.Count(entry => entry == "KeyDown"), 6, 8);
        Assert.Equal("KeyUp", log[^1]);
    }

    [Fact]
    public async Task OverflowIsListedByName()
    {
        await using var app = HeadlessApp.Start(() => new TestCanvas { BannerWidth = 500 }, new HeadlessOptions(300, 600));
        var tooWide = Assert.Throws<HeadlessAppException>(app.AssertNoOverflow);
        Assert.StartsWith("Content doesn't fit.\nroot goes past the viewport by 240, sideways.", tooWide.Message);
    }

    [Fact]
    public async Task TheAppSeesTheScreenItWasGiven()
    {
        TestCanvas scene = null!;
        await using var app = HeadlessApp.Start(() => scene = new TestCanvas(),
            new HeadlessOptions(390, 844) { PixelRatio = 3, ColorScheme = UiColorScheme.Dark });
        Assert.Equal((390f, 844f, 3f), (scene.Viewport.Width, scene.Viewport.Height, scene.Viewport.Scale));
        Assert.Equal(UiColorScheme.Dark, scene.Appearance.ColorScheme);
        await app.SetColorSchemeAsync(UiColorScheme.Light);
        Assert.Equal(UiColorScheme.Light, scene.Appearance.ColorScheme);
        await app.ResizeAsync(844, 390);
        Assert.Equal((844f, 390f, 3f), (scene.Viewport.Width, scene.Viewport.Height, scene.Viewport.Scale));
        await app.SetKeyboardHeightAsync(200);
        Assert.Equal((390f, 200f), (scene.Viewport.Height, scene.Viewport.BottomInset));
    }

    /// <summary>A heading, a button, two rows that each have a remove button, and a layer that can cover the button. It
    /// keeps what reached it.</summary>
    private sealed class TestCanvas(bool multiTouch = false)
        : BrowserUiCanvas(new BrowserUiHostOptions("test") { MultiTouch = multiTouch })
    {
        private static readonly TextStyle Body = new("Segoe UI", 16);
        private readonly List<string> log = [];

        public string Heading { get; set; } = "A heading";
        public bool Layer { get; init; }
        public float LayerWidth { get; init; } = 400;
        public float BannerWidth { get; init; }
        public bool Editing { get; init; }
        public Action<ArrangedElement>? OnTap { get; init; }
        public List<string> Activated { get; } = [];
        public List<int> PointerIds { get; } = [];
        public List<(int Delta, bool Horizontal)> Wheels { get; } = [];
        public float Pinched { get; private set; } = 1;
        public int PinchesStarted { get; private set; }
        public UiViewport Viewport { get; private set; }
        public UiAppearance Appearance { get; private set; }

        public void Redraw() => Host.Invalidate();

        /// <summary>What arrived since the last call.</summary>
        public string Log()
        {
            string entries = string.Join(' ', log);
            log.Clear();
            return entries;
        }

        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
        {
            Viewport = ui.Viewport;
            Appearance = ui.Appearance;
            using (ui.OpenElement("root", new ElementOptions
                   {
                       Layout = new ElementLayout(ElementDirection.Column, Padding: 20, Gap: 10)
                       {
                           Width = ElementSize.Grow, Height = ElementSize.Grow
                       }
                   }))
            {
                Label(ui, "heading", Heading);
                Button(ui, "save", "Save");
                if (BannerWidth > 0)
                {
                    using (ui.OpenElement("banner", new ElementOptions
                           {
                               Layout = new ElementLayout { Width = ElementSize.Fixed(BannerWidth), Height = ElementSize.Fixed(20) }
                           }))
                    {
                    }
                }

                foreach (string row in new[] { "first", "second" })
                {
                    using (ui.OpenElement(row, new ElementOptions()))
                    {
                        Button(ui, "remove", "Remove");
                    }
                }

                if (Layer)
                {
                    using (ui.OpenElement("layer", new ElementOptions
                           {
                               Layout = new ElementLayout
                               {
                                   Width = ElementSize.Fixed(LayerWidth), Height = ElementSize.Fixed(400)
                               },
                               Floating = new ElementFloating(),
                               Interaction = new ElementInteraction("layer")
                           }))
                    {
                    }
                }
            }
        }

        protected override void OnActivate(ArrangedElement element)
        {
            string action = element.Options.Interaction!.Value.Action;
            log.Add($"activate:{action}");
            Activated.Add(action);
            OnTap?.Invoke(element);
        }

        protected override bool IsTextEditorFocused() => Editing;

        protected override bool OnInput(UiInputEvent input)
        {
            log.Add(input.Kind.ToString());
            switch (input.Kind)
            {
                case UiInputKind.PointerDown or UiInputKind.PointerMoved or UiInputKind.PointerUp:
                    PointerIds.Add(input.PointerId);
                    break;
                case UiInputKind.PointerWheel:
                    Wheels.Add((input.WheelDelta, input.HorizontalWheel));
                    break;
                case UiInputKind.Pinch:
                    Pinched *= input.Scale;
                    PinchesStarted += input.IsRepeat ? 0 : 1;
                    break;
            }

            return true;
        }

        private static void Label(UiBuilder ui, string id, string text)
        {
            using (ui.OpenElement(id, new ElementOptions { Text = new ElementText(text, Body, new DrawColor(1, 1, 1)) }))
            {
            }
        }

        private static void Button(UiBuilder ui, string id, string label)
        {
            using (ui.OpenElement(id, new ElementOptions
                   {
                       Layout = new ElementLayout(Padding: 10),
                       Interaction = new ElementInteraction(id)
                   }))
            {
                Label(ui, "label", label);
            }
        }
    }
}
