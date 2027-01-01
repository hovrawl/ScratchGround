using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ScratchGround;

namespace IpadCompile;

/// <summary>The same measurements on every route: a cold build, edits of three sizes, a mistake, running the result.</summary>
public static class Bench
{
    public const string SampleProject = "docs/research/ipad-compile-spike/Sample/Sample.App/Sample.App.csproj";

    /// <summary>A workspace that was put in the app when it was built: resources named workspace/{name}/{path}.</summary>
    public static Workspace Embedded(string name)
    {
        var workspace = new Workspace();
        Assembly here = typeof(Bench).Assembly;
        foreach (string resource in here.GetManifestResourceNames().Where(r => r.StartsWith($"workspace/{name}/", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(here.GetManifestResourceStream(resource)!);
            workspace.Set(resource[$"workspace/{name}/".Length..].Replace('\\', '/'), reader.ReadToEnd());
        }

        return workspace;
    }

    public static async Task RunAsync(Action<string> say, bool big = true)
    {
        say($"runtime: {RuntimeInformation.FrameworkDescription} {RuntimeInformation.RuntimeIdentifier}, mono {Type.GetType("Mono.RuntimeStructs") is not null}, " +
            $"dynamic code supported {RuntimeFeature.IsDynamicCodeSupported}, compiled {RuntimeFeature.IsDynamicCodeCompiled}, processors {Environment.ProcessorCount}");
        var clock = Stopwatch.StartNew();
        Compiler compiler = Toolchain.Create();
        say($"toolchain ready: {clock.ElapsedMilliseconds} ms, {Memory()}");

        Workspace sample = Embedded("sample");
        await Build("sample, first", compiler, sample, SampleProject);
        await Edit("sample, edit in a method", compiler, sample, SampleProject, "docs/research/ipad-compile-spike/Sample/Sample.App/SampleApp.cs", "of {errands.Count} done", "of {errands.Count} finished");
        await Edit("sample, same again", compiler, sample, SampleProject, "docs/research/ipad-compile-spike/Sample/Sample.App/SampleApp.cs", "finished", "done");
        await Edit("sample, edit in the lower project", compiler, sample, SampleProject, "docs/research/ipad-compile-spike/Sample/Sample.Data/Errands.cs", "Market", "Shop");
        await Edit("sample, lower project's public shape", compiler, sample, SampleProject, "docs/research/ipad-compile-spike/Sample/Sample.Data/Errands.cs", "string Place, bool Done", "string Place, bool Done, int Order = 0");
        await Edit("sample, a mistake", compiler, sample, SampleProject, "docs/research/ipad-compile-spike/Sample/Sample.App/SampleApp.cs", "theme.Muted", "theme.Mutd");
        BuildResult good = await Edit("sample, put right", compiler, sample, SampleProject, "docs/research/ipad-compile-spike/Sample/Sample.App/SampleApp.cs", "theme.Mutd", "theme.Muted");

        Run(good, say);

        // Nothing but the compiler, the same lines on every platform: ScratchGround's own core and Kit, from source.
        if (big)
        {
            Workspace library = Embedded("library");
            int lines = library.Files.Where(file => file.Key.EndsWith(".cs")).Sum(file => file.Value.Count(c => c == '\n'));
            say($"library: {library.Files.Count} files, {lines} lines");
            Compiler alone = Toolchain.Create(withHost: false);
            await Build("library, first", alone, library, "ScratchGround.Kit/ScratchGround.Kit.csproj");
            await Edit("library, edit in a Kit method", alone, library, "ScratchGround.Kit/ScratchGround.Kit.csproj", "ScratchGround.Kit/Controls/KitListRow.cs", "Gap: 10", "Gap: 11");
            await Edit("library, edit in a core method", alone, library, "ScratchGround.Kit/ScratchGround.Kit.csproj", "ScratchGround.Ui.Core/Layout/UiLayout.cs", "{", "{ ", once: true);
        }

        foreach ((string name, string project, string edit, string from, string to) in Extra)
        {
            Workspace other = Embedded(name);
            int lines = other.Files.Where(file => file.Key.EndsWith(".cs")).Sum(file => file.Value.Count(c => c == '\n'));
            say($"{name}: {other.Files.Count} files, {lines} lines");
            await Build($"{name}, first", compiler, other, project);
            await Edit($"{name}, edit in a method", compiler, other, project, edit, from, to);
            await Edit($"{name}, same again", compiler, other, project, edit, to, from);
        }

        say($"at the end: {Memory()}");

        async Task<BuildResult> Edit(string what, Compiler with, Workspace workspace, string project, string file, string from, string to, bool once = false)
        {
            string text = workspace.Files[file];
            if (!text.Contains(from))
            {
                throw new InvalidOperationException($"{file} has no '{from}'");
            }

            int at = text.IndexOf(from, StringComparison.Ordinal);
            workspace.Set(file, once ? text[..at] + to + text[(at + from.Length)..] : text.Replace(from, to));
            return await Build(what, with, workspace, project);
        }

        async Task<BuildResult> Build(string what, Compiler with, Workspace workspace, string project)
        {
            BuildResult result = await with.BuildAsync(workspace, project);
            string parts = string.Join(", ", result.Milliseconds.Where(part => part.Key != "total" && part.Value >= 1).Select(part => $"{part.Key} {part.Value:0}"));
            say($"{what}: {(result.Succeeded ? "built" : "FAILED")} in {result.Milliseconds["total"]:0} ms ({parts}); " +
                $"{result.Assemblies.Count(a => !a.Reused)} compiled, {result.Assemblies.Count(a => a.Reused)} reused, {result.Assemblies.Sum(a => a.Pe.Length) / 1024} KB");
            foreach (Problem problem in result.Problems.Where(p => p.Severity == "error" || what.Contains("sample, first")).Take(6))
            {
                say($"    {problem}");
            }

            foreach (string gap in result.Unsupported.Where(_ => what.EndsWith("first")).Take(6))
            {
                say($"    not done: {gap}");
            }

            return result;
        }
    }

    public static (string Name, string Project, string Edit, string From, string To)[] Extra { get; set; } = [];

    private static void Run(BuildResult build, Action<string> say)
    {
        var clock = Stopwatch.StartNew();
        PreviewLoader.Loaded loaded = PreviewLoader.Load(build, 1);
        double load = clock.Elapsed.TotalMilliseconds;
        string state = loaded.App.SaveState()!;
        loaded.App.RestoreState(state);
        var measure = new FixedMeasure();
        var layout = new UiLayout(measure);
        ElementFrame? frame = null;
        clock.Restart();
        frame = Frame();
        double first = clock.Elapsed.TotalMilliseconds;
        for (int i = 0; i < 300; i++)
        {
            Frame();
        }

        clock.Restart();
        for (int i = 0; i < 200; i++)
        {
            Frame();
        }

        say($"ran it: load {load:0.0} ms, first frame {first:0.0} ms, then {clock.Elapsed.TotalMilliseconds / 200:0.00} ms a frame to describe and lay out {frame!.Elements.Count} elements; state {state}");
        int alive = Unload(build);
        say($"20 builds loaded and let go: {alive} still in memory, {Memory()}");

        ElementFrame Frame()
        {
            var ui = new UiBuilder();
            loaded.App.Describe(ui, measure);
            return layout.Arrange(ui, 820, 1180);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Unload(BuildResult build)
    {
        var left = new List<WeakReference>();
        for (int i = 0; i < 20; i++)
        {
            One(i);
        }

        for (int i = 0; i < 6; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        return left.Count(reference => reference.IsAlive);

        [MethodImpl(MethodImplOptions.NoInlining)]
        void One(int i)
        {
            PreviewLoader.Loaded loaded = PreviewLoader.Load(build, 100 + i);
            left.Add(new WeakReference(loaded.Context));
            loaded.Context.Unload();
        }
    }

    public static string Memory() => $"{GC.GetTotalMemory(false) / 1048576} MB managed, {Environment.WorkingSet / 1048576} MB in all";

    private sealed class FixedMeasure : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) => new(text.Length * style.Size * 0.5f, style.Size * 1.2f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            float width = text.Length * style.Size * 0.5f;
            return !shape.Wrap || width <= shape.MaxWidth
                ? new(width, style.Size * 1.2f)
                : new(shape.MaxWidth, MathF.Ceiling(width / Math.Max(1f, shape.MaxWidth)) * style.Size * 1.2f);
        }
    }
}
