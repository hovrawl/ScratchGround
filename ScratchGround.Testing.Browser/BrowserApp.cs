using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Playwright;
using ScratchGround.Automation;

namespace ScratchGround.Testing;

/// <summary>An app running in a real browser, driven by Playwright.</summary>
/// <remarks>
/// <para>
/// The app must attach <see cref="UiAutomation"/> once it has mounted, because a canvas tells the browser nothing about
/// what is on it. Input goes through the browser itself, as a person's does.
/// </para>
/// <para>
/// Time here is real: <see cref="UiApp.AdvanceAsync"/> waits. What a test finds and reads is the app's last frame;
/// colours and draw commands aren't sent, so check looks with <see cref="UiApp.AssertPictureAsync"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// await using var app = await BrowserApp.StartAsync(new BrowserOptions("artifacts/app/wwwroot", "app"));
/// await app.Get("increment").TapAsync();
/// await app.AssertPictureAsync("counted");
/// </code>
/// </example>
public sealed class BrowserApp : UiApp
{
    // One browser of each kind for the whole run. Each app gets a context of its own, which is what keeps tests apart.
    private static readonly ConcurrentDictionary<(BrowserKind Kind, bool Show), Lazy<Task<IBrowser>>> Browsers = new();

    // Waits for the frames an input leads to, then reads the last one. The first two always pass: an input can lead to a
    // frame that asks for another, and a resize is only noticed at the end of a frame. An animating app always wants
    // another, so it gets just those.
    private const string CatchUpScript = """
        async id => {
            const app = globalThis.scratchground?.automation?.apps?.[id];
            if (!app) {
                return null;
            }
            for (let frames = 1; frames <= 20; frames++) {
                await new Promise(done => requestAnimationFrame(done));
                const state = JSON.parse(app.ask('{"op":"state"}'));
                if (state.stopped || (frames >= 2 && (state.animating || !state.pending))) {
                    break;
                }
            }
            return app.ask('{"op":"frame"}');
        }
        """;

    private readonly IBrowserContext context;
    private readonly BrowserOptions options;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly ConcurrentQueue<string> errors = new();
    private readonly Dictionary<int, (float X, float Y)> fingers = [];
    private ICDPSession? devTools;
    private ElementFrame? frame;
    private float originX, originY;
    private bool busy, disposed;

    private BrowserApp(IBrowserContext context, IPage page, BrowserOptions options)
    {
        this.context = context;
        this.options = options;
        Page = page;
        page.PageError += (_, error) => errors.Enqueue(error);
        page.Console += (_, message) =>
        {
            if (message.Type == "error")
            {
                errors.Enqueue(message.Text);
            }
        };
    }

    /// <summary>Opens an app in a browser and waits for its first frame.</summary>
    /// <param name="options">Which app, and the screen.</param>
    /// <returns>The running app. Dispose it at the end of the test.</returns>
    /// <exception cref="UiTestException">The app didn't start, or doesn't attach <see cref="UiAutomation"/>.</exception>
    public static async Task<BrowserApp> StartAsync(BrowserOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool isAddress = Uri.TryCreate(options.Site, UriKind.Absolute, out Uri? address) && address.Scheme is "http" or "https";
        if (!isAddress && !File.Exists(Path.Combine(options.Site, "index.html")))
        {
            throw new DirectoryNotFoundException($"There is no published app at {Path.GetFullPath(options.Site)}: it has no index.html.");
        }

        IBrowser browser = await Browsers.GetOrAdd((options.Browser, options.Show),
            wanted => new Lazy<Task<IBrowser>>(() => LaunchAsync(wanted.Kind, wanted.Show))).Value;
        IBrowserContext context = await browser.NewContextAsync(new BrowserNewContextOptions
        {
            ViewportSize = new ViewportSize { Width = options.Width, Height = options.Height },
            DeviceScaleFactor = options.PixelRatio,
            ColorScheme = Scheme(options.ColorScheme),
            HasTouch = options.Browser == BrowserKind.Chromium
        });
        BrowserApp? app = null;
        try
        {
            if (!isAddress)
            {
                await SiteFiles.ServeAsync(context, options.Site);
            }

            app = new BrowserApp(context, await context.NewPageAsync(), options);
            BrowserApp started = app;
            string url = $"{(isAddress ? options.Site.TrimEnd('/') : SiteFiles.Origin)}/{options.Page.TrimStart('/')}";
            await app.StepAsync($"open {options.CanvasId} at {options.Width}x{options.Height}", () => started.OpenAsync(url));
            return app;
        }
        catch
        {
            await context.CloseAsync();
            throw;
        }
    }

    /// <summary>The page the app is on, for what this driver doesn't cover.</summary>
    public IPage Page { get; }

    /// <inheritdoc/>
    public override ElementFrame Frame => frame ?? throw new InvalidOperationException("The app has not drawn a frame.");

    /// <inheritdoc/>
    public override double Now => clock.Elapsed.TotalSeconds;

    /// <inheritdoc/>
    public override bool IsBusy => busy;

    /// <summary>Closes the page.</summary>
    /// <returns>A task that completes when it is closed.</returns>
    public override async ValueTask DisposeAsync()
    {
        if (!disposed)
        {
            disposed = true;
            await context.CloseAsync();
        }
    }

    internal override ElementFrame? FrameOrNull => frame;

    internal override string PictureSet =>
        $"{options.Browser.ToString().ToLowerInvariant()}-{(OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "mac" : "linux")}";

    internal override Task PointerAsync(PointerStep step) => step.Kind switch
    {
        UiPointerKind.Touch => TouchAsync(step),
        UiPointerKind.Pen => PenAsync(step),
        _ => MouseAsync(step)
    };

    internal override Task WheelAsync(float x, float y, int delta, bool horizontal, UiModifiers modifiers) =>
        HoldingAsync(modifiers, async () =>
        {
            await Page.Mouse.MoveAsync(originX + x, originY + y);
            // Browsers scroll 100 pixels a notch, down and right being positive.
            float pixels = delta / 1.2f;
            await Page.Mouse.WheelAsync(horizontal ? pixels : 0, horizontal ? 0 : -pixels);
        });

    internal override async Task KeyAsync(UiKey key, bool down, bool repeat, UiModifiers modifiers)
    {
        string code = BrowserKeys.ToCode(key);
        if (down)
        {
            if (!repeat)
            {
                await HoldAsync(modifiers, down: true);
            }

            await Page.Keyboard.DownAsync(code);
        }
        else
        {
            await Page.Keyboard.UpAsync(code);
            await HoldAsync(modifiers, down: false);
        }
    }

    internal override Task TypeCharacterAsync(string character) => character switch
    {
        "\n" => Page.Keyboard.PressAsync("Enter"),
        "\t" => Page.Keyboard.PressAsync("Tab"),
        // Presses its key where a US keyboard has one, and otherwise enters it as an input method would.
        _ => Page.Keyboard.TypeAsync(character)
    };

    internal override async Task SetSizeAsync(float width, float height)
    {
        // The canvas may share the page with other things, so grow the window by what the canvas should grow.
        PageViewportSizeResult window = Page.ViewportSize!;
        DrawRect now = Frame.Viewport;
        await Page.SetViewportSizeAsync((int)MathF.Round(window.Width + width - now.Width),
            (int)MathF.Round(window.Height + height - now.Height));
    }

    internal override Task ChangeColorSchemeAsync(UiColorScheme scheme) =>
        Page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = Scheme(scheme) });

    internal override Task PassAsync(double seconds) =>
        seconds <= 0 ? Task.CompletedTask : Task.Delay(TimeSpan.FromSeconds(seconds));

    internal override async Task CatchUpAsync()
    {
        string answer = await Page.EvaluateAsync<string?>(CatchUpScript, options.CanvasId) ??
            throw Failure($"The app on canvas '{options.CanvasId}' can't be read any more; the page may have reloaded.{PageErrors()}");
        Read(answer);
        await FindCanvasAsync();
    }

    internal override async Task<ElementFrame> ArrangedAsync()
    {
        string answer = await Page.EvaluateAsync<string>(
            "id => globalThis.scratchground.automation.apps[id].ask('{\"op\":\"arranged\"}')", options.CanvasId);
        using JsonDocument document = JsonDocument.Parse(answer);
        return FrameWire.Read(document.RootElement.GetProperty("frame"));
    }

    internal override async Task<byte[]?> TakePictureAsync() =>
        await Page.Locator(CanvasSelector).ScreenshotAsync(new LocatorScreenshotOptions { Scale = ScreenshotScale.Device });

    private string CanvasSelector => $"canvas[id={JsonSerializer.Serialize(options.CanvasId)}]";

    private static async Task<IBrowser> LaunchAsync(BrowserKind kind, bool show)
    {
        IPlaywright playwright = await Playwright.CreateAsync();
        IBrowserType type = kind switch
        {
            BrowserKind.Firefox => playwright.Firefox,
            BrowserKind.WebKit => playwright.Webkit,
            _ => playwright.Chromium
        };
        return await type.LaunchAsync(new BrowserTypeLaunchOptions { Headless = !show });
    }

    private static ColorScheme Scheme(UiColorScheme scheme) => scheme switch
    {
        UiColorScheme.Light => ColorScheme.Light,
        UiColorScheme.Dark => ColorScheme.Dark,
        _ => ColorScheme.NoPreference
    };

    private async Task OpenAsync(string url)
    {
        float timeout = (float)options.StartTimeout.TotalMilliseconds;
        await Page.GotoAsync(url, new PageGotoOptions { Timeout = timeout });
        try
        {
            await Page.WaitForFunctionAsync(
                "id => { const app = globalThis.scratchground?.automation?.apps?.[id]; return app && 'frame' in JSON.parse(app.ask('{\"op\":\"frame\"}')); }",
                options.CanvasId, new PageWaitForFunctionOptions { Timeout = timeout });
        }
        catch (TimeoutException exception)
        {
            throw Failure($"No app on canvas '{options.CanvasId}' could be read within {options.StartTimeout.TotalSeconds:0} s. " +
                          "It must call UiAutomation.AttachAsync(canvas) after MountAsync, which a Release build leaves out " +
                          $"unless it is built with -p:UiAutomation=true.{PageErrors()}", exception);
        }
    }

    private void Read(string answer)
    {
        using JsonDocument document = JsonDocument.Parse(answer);
        JsonElement root = document.RootElement;
        if (root.TryGetProperty("error", out JsonElement error))
        {
            throw Failure($"The app couldn't be read: {error.GetString()}");
        }

        busy = root.GetProperty("animating").GetBoolean() || root.GetProperty("pending").GetBoolean();
        if (root.TryGetProperty("frame", out JsonElement drawn))
        {
            frame = FrameWire.Read(drawn);
        }

        if (root.TryGetProperty("stopped", out JsonElement stopped))
        {
            throw Failure($"The app threw and stopped: {stopped.GetString()}");
        }
    }

    private async Task FindCanvasAsync()
    {
        float[] at = await Page.EvaluateAsync<float[]>(
            "id => { const box = document.getElementById(id).getBoundingClientRect(); return [box.left, box.top]; }",
            options.CanvasId);
        (originX, originY) = (at[0], at[1]);
    }

    private string PageErrors() => errors.IsEmpty ? "" : $"\nThe page reported:\n  {string.Join("\n  ", errors.TakeLast(5))}";

    private Task MouseAsync(PointerStep step) => HoldingAsync(step.Modifiers, async () =>
    {
        MouseButton button = step.Button switch
        {
            UiPointerButton.Secondary => MouseButton.Right,
            UiPointerButton.Middle => MouseButton.Middle,
            _ => MouseButton.Left
        };
        switch (step.Action)
        {
            case PointerAction.Move:
                await Page.Mouse.MoveAsync(originX + step.X, originY + step.Y);
                break;
            case PointerAction.Down:
                await Page.Mouse.MoveAsync(originX + step.X, originY + step.Y);
                await Page.Mouse.DownAsync(new MouseDownOptions { Button = button });
                break;
            case PointerAction.Up:
                await Page.Mouse.MoveAsync(originX + step.X, originY + step.Y);
                await Page.Mouse.UpAsync(new MouseUpOptions { Button = button });
                break;
            default:
                throw new ArgumentException("A browser never cancels a mouse. Use a finger or a pen.");
        }
    });

    // Playwright only taps with one finger, so fingers go through Chromium's own protocol, which takes every finger still
    // down each time: one that is missing has lifted.
    private async Task TouchAsync(PointerStep step)
    {
        if (step.Action is PointerAction.Move && !fingers.ContainsKey(step.Id))
        {
            // A finger that isn't down isn't anywhere.
            return;
        }

        if (step.Action is PointerAction.Down or PointerAction.Move)
        {
            fingers[step.Id] = (originX + step.X, originY + step.Y);
        }
        else
        {
            if (fingers.ContainsKey(step.Id) && step.Action == PointerAction.Up && fingers[step.Id] != (originX + step.X, originY + step.Y))
            {
                await TouchAsync(step with { Action = PointerAction.Move });
            }

            fingers.Remove(step.Id);
        }

        string type = step.Action switch
        {
            PointerAction.Down => "touchStart",
            PointerAction.Cancel => "touchCancel",
            PointerAction.Up when fingers.Count == 0 => "touchEnd",
            _ => "touchMove"
        };
        if (step.Action == PointerAction.Cancel)
        {
            // The browser takes them all or none.
            fingers.Clear();
        }

        await SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        {
            ["type"] = type,
            ["touchPoints"] = fingers.Select(finger => new Dictionary<string, object>
            {
                ["id"] = finger.Key,
                ["x"] = finger.Value.X,
                ["y"] = finger.Value.Y
            }).ToArray(),
            ["modifiers"] = ProtocolModifiers(step.Modifiers)
        });
    }

    private Task PenAsync(PointerStep step)
    {
        string button = step.Button switch
        {
            UiPointerButton.Secondary => "right",
            UiPointerButton.Middle => "middle",
            _ => "left"
        };
        string type = step.Action switch
        {
            PointerAction.Down => "mousePressed",
            PointerAction.Up => "mouseReleased",
            PointerAction.Move => "mouseMoved",
            _ => throw new ArgumentException("A test can't cancel a pen in a browser. Use a finger.")
        };
        return SendAsync("Input.dispatchMouseEvent", new Dictionary<string, object>
        {
            ["type"] = type,
            ["x"] = originX + step.X,
            ["y"] = originY + step.Y,
            ["button"] = step.Action == PointerAction.Move ? "none" : button,
            ["clickCount"] = step.Action == PointerAction.Move ? 0 : 1,
            ["pointerType"] = "pen",
            ["modifiers"] = ProtocolModifiers(step.Modifiers)
        });
    }

    private async Task SendAsync(string method, Dictionary<string, object> arguments)
    {
        if (options.Browser != BrowserKind.Chromium)
        {
            throw new NotSupportedException("Fingers and pens need Chromium; the other browsers can only be given a mouse.");
        }

        devTools ??= await context.NewCDPSessionAsync(Page);
        await devTools.SendAsync(method, arguments);
    }

    private static int ProtocolModifiers(UiModifiers modifiers) =>
        (modifiers.HasFlag(UiModifiers.Alt) ? 1 : 0) | (modifiers.HasFlag(UiModifiers.Control) ? 2 : 0) |
        (modifiers.HasFlag(UiModifiers.Meta) ? 4 : 0) | (modifiers.HasFlag(UiModifiers.Shift) ? 8 : 0);

    private async Task HoldingAsync(UiModifiers modifiers, Func<Task> action)
    {
        await HoldAsync(modifiers, down: true);
        await action();
        await HoldAsync(modifiers, down: false);
    }

    private async Task HoldAsync(UiModifiers modifiers, bool down)
    {
        foreach (UiModifiers key in (UiModifiers[])[UiModifiers.Control, UiModifiers.Alt, UiModifiers.Shift, UiModifiers.Meta])
        {
            if (modifiers.HasFlag(key))
            {
                await (down ? Page.Keyboard.DownAsync(key.ToString()) : Page.Keyboard.UpAsync(key.ToString()));
            }
        }
    }
}
