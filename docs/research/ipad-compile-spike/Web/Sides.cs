using System.Runtime.InteropServices.JavaScript;
using System.Text.Json;
using System.Text.Json.Serialization;
using IpadCompile;
using ScratchGround;
using ScratchGround.Kit;

/// <summary>In the worker: holds the repository's files and the compiler.</summary>
internal static partial class WorkerSide
{
    private static readonly Workspace Files = new();
    private static Compiler? compiler;
    private static BuildResult? last;

    [JSExport]
    internal static void Set(string path, string? text) => Files.Set(path, text);

    /// <summary>Builds and answers as JSON: problems, times and the assemblies' names. Take the bytes with Assembly.</summary>
    [JSExport]
    internal static async Task<string> Build(string project)
    {
        compiler ??= Toolchain.Create();
        last = await compiler.BuildAsync(Files, project);
        return JsonSerializer.Serialize(new BuildAnswer(last.Succeeded, [.. last.Assemblies.Select(a => a.Name)], [.. last.Problems],
            [.. last.Unsupported], last.Milliseconds["total"], Bench.Memory()), AnswerJson.Default.BuildAnswer);
    }

    private static GitHubSource? source;

    /// <summary>Follows a branch on GitHub.</summary>
    [JSExport]
    internal static void Follow(string api, string repository, string branch, string folders)
    {
        string[] under = folders.Split(',');
        source = new GitHubSource(new HttpClient(), api, repository, branch,
            path => (path.EndsWith(".cs") || path.EndsWith(".csproj") || path.EndsWith(".props")) && under.Any(path.StartsWith));
    }

    /// <summary>The number of files that changed, or -1 when the branch hasn't moved.</summary>
    [JSExport]
    internal static async Task<int> Pull() => await source!.PullAsync(Files) ?? -1;

    [JSExport]
    internal static string Commit() => source!.Commit;

    [JSExport]
    internal static byte[] Assembly(int index) => last!.Assemblies[index].Pe;

    [JSExport]
    internal static byte[] Symbols(int index) => last!.Assemblies[index].Pdb;
}

public sealed record BuildAnswer(
    bool Succeeded, string[] Assemblies, Problem[] Problems, string[] Unsupported, double Milliseconds, string Memory);

[JsonSerializable(typeof(BuildAnswer))]
internal sealed partial class AnswerJson : JsonSerializerContext;

/// <summary>In the page: runs the newest build on the canvas.</summary>
internal static partial class PageSide
{
    private static readonly List<CompiledAssembly> Arriving = [];
    private static PreviewCanvas canvas = null!;
    private static int builds;

    public static async Task StartAsync()
    {
        canvas = new PreviewCanvas();
        await canvas.MountAsync();
    }

    [JSExport]
    internal static void Take(string name, byte[] pe, byte[] pdb) => Arriving.Add(new CompiledAssembly(name, pe, pdb, false));

    /// <summary>Swaps the running app for the assemblies taken since the last call.</summary>
    [JSExport]
    internal static string Show()
    {
        var build = new BuildResult(true, Arriving.ToArray(), [], [], new Dictionary<string, double>());
        Arriving.Clear();
        return canvas.Swap(PreviewLoader.Load(build, ++builds));
    }

    private sealed class PreviewCanvas() : BrowserUiCanvas(new BrowserUiHostOptions("preview") { AspectRenderer = new KitAspectRenderer() })
    {
        private PreviewLoader.Loaded? running;

        public string Swap(PreviewLoader.Loaded next)
        {
            string kept = "";
            try
            {
                if (running?.App.SaveState() is { } state)
                {
                    next.App.RestoreState(state);
                    kept = "kept its state";
                }
            }
            catch (Exception error)
            {
                kept = $"state not kept: {error.Message}";
            }

            next.App.Invalidate = Host.Invalidate;
            running?.Context.Unload();
            running = next;
            Host.Invalidate();
            return kept;
        }

        // An app that is being written throws now and then. Say so on the canvas instead of stopping.
        private T Guard<T>(Func<PreviewApp, T> call, T otherwise)
        {
            try
            {
                return running is { } app ? call(app.App) : otherwise;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine($"PREVIEW THREW {error}");
                return otherwise;
            }
        }

        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout)
        {
            if (running is null)
            {
                KitText.Label(ui, "waiting", "Waiting for the first build", new TextStyle("Segoe UI", 16), new DrawColor(0.5f, 0.5f, 0.5f));
                return;
            }

            running.App.Describe(ui, layout);
        }

        protected override ElementFrame PresentFrame(ElementFrame arranged) => Guard(app => app.PresentFrame(arranged), arranged);
        protected override void OnActivate(ArrangedElement element) => Guard(app => { app.OnActivate(element); return true; }, false);
        protected override bool OnInput(UiInputEvent input) => Guard(app => app.OnInput(input), false);
        protected override bool HasActiveAnimations() => Guard(app => app.HasActiveAnimations(), false);
        protected override void AdvanceAnimations(double elapsed, double delta) => Guard(app => { app.AdvanceAnimations(elapsed, delta); return true; }, false);
    }
}
