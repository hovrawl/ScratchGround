using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Net.WebSockets;
using System.Text;
using ScratchGround.Automation;
using ScratchGround.Testing;

namespace ScratchGround.Mcp;

/// <summary>The apps the server can use now: those it started, and those that connected by themselves.</summary>
internal sealed class RunningApps : IAsyncDisposable
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(120);

    private readonly ConcurrentDictionary<string, RunningApp> running = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<LiveApp>> expected = new();
    private readonly LinkListener listener;

    internal RunningApps(AppsFile file)
    {
        File = file;
        listener = new LinkListener(Connected);
        OpenLink = listener.NewLink();
    }

    internal AppsFile File { get; }

    /// <summary>For an app the server didn't start: a page somebody has open, or a program run from an editor.</summary>
    internal AutomationLink OpenLink { get; }

    internal IReadOnlyList<RunningApp> All
    {
        get
        {
            foreach ((string name, RunningApp app) in running)
            {
                if (app.HasEnded)
                {
                    running.TryRemove(name, out _);
                }
            }

            return [.. running.Values.OrderBy(app => app.Name, StringComparer.OrdinalIgnoreCase)];
        }
    }

    /// <summary>One app: the only one when no name is given.</summary>
    internal RunningApp Find(string? name)
    {
        IReadOnlyList<RunningApp> all = All;
        if (string.IsNullOrWhiteSpace(name))
        {
            return all switch
            {
                [{ } only] => only,
                [] => throw new UiTestException("No app is running. Start one with start_app, or see how to connect one with apps."),
                _ => throw new UiTestException($"Several apps are running: {string.Join(", ", all.Select(app => app.Name))}. Say which.")
            };
        }

        return all.FirstOrDefault(app => string.Equals(app.Name, name, StringComparison.OrdinalIgnoreCase)) ??
            throw new UiTestException($"No app called {name} is running.{(all.Count == 0 ? "" : $" These are: {string.Join(", ", all.Select(app => app.Name))}.")}");
    }

    internal async Task<RunningApp> StartAsync(string name, int? width, int? height, float? pixelRatio, UiColorScheme? colorScheme)
    {
        if (!File.Apps.TryGetValue(name, out AppEntry? entry))
        {
            throw new UiTestException($"{AppsFile.Name} doesn't list an app called {name}. " +
                (File.Apps.Count == 0 ? "It lists none." : $"It lists: {string.Join(", ", File.Apps.Keys)}."));
        }

        if (All.Any(app => string.Equals(app.Name, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new UiTestException($"{name} is already running. Stop it first to start it afresh.");
        }

        RunningApp started = entry.Site is not null
            ? await OpenAsync(name, entry, width, height, pixelRatio, colorScheme)
            : await RunAsync(name, entry, width, height, colorScheme);
        running[name] = started;
        return started;
    }

    internal async Task StopAsync(string name)
    {
        RunningApp app = Find(name);
        running.TryRemove(app.Name, out _);
        await app.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        listener.Dispose();
        foreach (RunningApp app in running.Values)
        {
            await app.DisposeAsync();
        }
    }

    private async Task<RunningApp> OpenAsync(string name, AppEntry entry, int? width, int? height, float? pixelRatio,
        UiColorScheme? colorScheme)
    {
        bool isAddress = Uri.TryCreate(entry.Site, UriKind.Absolute, out Uri? address) && address.Scheme is "http" or "https";
        var options = new BrowserOptions(isAddress ? entry.Site! : Path.Combine(File.Folder, entry.Site!), entry.Canvas)
        {
            Page = entry.Page,
            Show = entry.Show
        };
        BrowserApp app = await BrowserApp.StartAsync(options with
        {
            Width = width ?? options.Width,
            Height = height ?? options.Height,
            PixelRatio = pixelRatio ?? options.PixelRatio,
            ColorScheme = colorScheme ?? options.ColorScheme
        });
        var log = new AppLog();
        app.Page.Console += (_, message) => log.Add($"{message.Type}: {message.Text}");
        app.Page.PageError += (_, error) => log.Add($"error: {error}");
        return new RunningApp(name, app, log, "a browser");
    }

    private async Task<RunningApp> RunAsync(string name, AppEntry entry, int? width, int? height, UiColorScheme? colorScheme)
    {
        AutomationLink link = listener.NewLink();
        var arrival = new TaskCompletionSource<LiveApp>(TaskCreationOptions.RunContinuationsAsynchronously);
        expected[link.Token] = arrival;
        var start = new ProcessStartInfo(entry.Run!)
        {
            WorkingDirectory = File.Folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            // Its input isn't ours to give: ours is the assistant's.
            RedirectStandardInput = true,
            UseShellExecute = false
        };
        foreach (string argument in entry.Arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment[UiAutomation.ConnectionVariable] = link.ToString();
        var log = new AppLog();
        Process process = Process.Start(start) ?? throw new UiTestException($"{entry.Run} didn't start.");
        process.OutputDataReceived += (_, line) => log.Add(line.Data);
        process.ErrorDataReceived += (_, line) => log.Add(line.Data);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        try
        {
            Task ended = process.WaitForExitAsync();
            Task first = await Task.WhenAny(arrival.Task, ended, Task.Delay(StartTimeout));
            if (first != arrival.Task)
            {
                throw new UiTestException((first == ended
                    ? $"{name} ended before it connected (exit code {process.ExitCode})."
                    : $"{name} didn't connect within {StartTimeout.TotalSeconds:0} s. It must call UiAutomation.AttachAsync, and a Release build leaves that out unless built with -p:UiAutomation=true.") +
                    $"\nIts output:\n{log.Read(30)}");
            }

            var app = new RunningApp(name, await arrival.Task, log, "its own window", process);
            await app.App.StepAsync("start", async () =>
            {
                await app.App.CatchUpAsync();
                if (width is not null || height is not null)
                {
                    await app.App.SetSizeAsync(width ?? app.App.Frame.Viewport.Width, height ?? app.App.Frame.Viewport.Height);
                }

                if (colorScheme is { } scheme)
                {
                    await app.App.ChangeColorSchemeAsync(scheme);
                }
            });
            return app;
        }
        catch
        {
            Kill(process);
            throw;
        }
        finally
        {
            expected.TryRemove(link.Token, out _);
        }
    }

    private void Connected(string token, string name, WebSocket socket)
    {
        var app = new LiveApp(name, socket);
        if (expected.TryGetValue(token, out TaskCompletionSource<LiveApp>? arrival))
        {
            arrival.TrySetResult(app);
        }
        else if (token == OpenLink.Token)
        {
            string free = name;
            for (int number = 2; !running.TryAdd(free, new RunningApp(free, app, new AppLog(), "somebody's own window or tab")); number++)
            {
                if (running.TryGetValue(free, out RunningApp? old) && old.HasEnded)
                {
                    running.TryRemove(free, out _);
                }
                else
                {
                    free = string.Create(CultureInfo.InvariantCulture, $"{name}-{number}");
                }
            }
        }
        else
        {
            // An app that was given up on.
            socket.Abort();
        }
    }

    internal static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It has ended already.
        }

        process.Dispose();
    }
}

/// <summary>One app in use. The server's calls to it go one at a time.</summary>
internal sealed class RunningApp(string name, UiApp app, AppLog log, string place, Process? process = null) : IAsyncDisposable
{
    private readonly SemaphoreSlim turn = new(1);

    internal string Name => name;
    internal UiApp App => app;
    internal AppLog Log => log;

    /// <summary>Where it runs, in words.</summary>
    internal string Place => place;

    internal bool HasEnded => app is LiveApp { IsConnected: false };

    internal async Task<T> UseAsync<T>(Func<UiApp, Task<T>> use)
    {
        await turn.WaitAsync();
        try
        {
            return await use(app);
        }
        finally
        {
            turn.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
        if (process is not null)
        {
            RunningApps.Kill(process);
        }
    }
}

/// <summary>The last lines an app wrote.</summary>
internal sealed class AppLog
{
    private const int Kept = 500;
    private readonly Queue<string> lines = new();

    internal void Add(string? line)
    {
        if (line is null)
        {
            return;
        }

        lock (lines)
        {
            lines.Enqueue(line);
            if (lines.Count > Kept)
            {
                lines.Dequeue();
            }
        }
    }

    internal string Read(int last)
    {
        lock (lines)
        {
            return lines.Count == 0 ? "(nothing)" : new StringBuilder().AppendJoin('\n', lines.TakeLast(last)).ToString();
        }
    }
}
