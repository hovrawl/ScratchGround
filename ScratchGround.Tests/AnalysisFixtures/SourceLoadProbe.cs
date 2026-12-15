// Run from the repository root: dotnet run --file ScratchGround.Tests/AnalysisFixtures/SourceLoadProbe.cs
#:property TargetFramework=net11.0-windows
#:property AssemblyName=ScratchGround.Tests
#:property PublishAot=false
#:project ../../Apps/ScratchGround.Visualiser/ScratchGround.Visualiser.csproj

using System.Diagnostics;
using ScratchGround;
using ScratchGround.Visualiser;
using ScratchGround.Visualiser.Analysis;

internal static class SourceLoadProbe
{
    [STAThread]
    private static int Main(string[] args)
    {
        string path = args.FirstOrDefault(argument => argument != "--window") ??
                      Path.GetFullPath("Apps/ScratchGround.Dock/ScratchGround.Dock.csproj");
        using var session = new AnalysisSession(new RoslynAnalysisBackend());
        Console.WriteLine($"Loading {path}");
        if (!args.Contains("--window"))
        {
            session.StartLoad(new(path));
            var clock = Stopwatch.StartNew();
            while (!session.HasPendingCompletion && clock.Elapsed < TimeSpan.FromSeconds(90))
            {
                Thread.Sleep(100);
            }

            if (!session.TryDequeue(out AnalysisCompletion completion))
            {
                Console.WriteLine("Timed out waiting for analysis completion.");
                return 1;
            }

            Console.WriteLine(completion.Error ?? $"Loaded {completion.Index!.Nodes.Count} nodes.");
            return completion.Error is null ? 0 : 1;
        }

        using var host = new WindowsUiHost(new WindowsUiHostOptions(
            "Bounded source-load probe", new(80, 80, 1120, 720), topmost: false));
        using var scene = new VisualiserScene(session);
        var timer = Stopwatch.StartNew();
        bool started = false;
        bool finished = false;
        bool succeeded = false;
        string? lastProgress = null;
        int result = host.Run(layout =>
        {
            if (!started)
            {
                started = true;
                scene.LoadSource(new(path));
            }

            bool completed = session.HasPendingCompletion;
            IReadOnlyList<ElementDescription> description = scene.Describe(false, (ITextEditorLayout)layout);
            if (completed)
            {
                finished = true;
            }

            return description;
        }, _ => { }, new WindowsUiHostCallbacks
        {
            HasActiveAnimations = () => true,
            AdvanceAnimations = now =>
            {
                scene.AdvanceAnimations(now);
                if (finished || timer.Elapsed > TimeSpan.FromSeconds(90))
                {
                    host.Close();
                }
            },
            PresentFrame = frame =>
            {
                ElementFrame presented = scene.PresentFrame(frame);
                string? progress = presented.Commands.OfType<TextBoxCommand>()
                    .FirstOrDefault(command => command.Text.StartsWith("Loading ·"))?.Text;
                if (progress is not null && progress != lastProgress)
                {
                    Console.WriteLine(progress);
                    lastProgress = progress;
                }
                if (finished)
                {
                    string status = presented.Commands.OfType<TextBoxCommand>()
                        .First(command => command.Text.Contains("showing", StringComparison.OrdinalIgnoreCase) ||
                                          command.Text.Contains("Source load failed", StringComparison.Ordinal)).Text;
                    Console.WriteLine(status);
                    succeeded = !status.Contains("failed", StringComparison.OrdinalIgnoreCase);
                }

                return presented;
            }
        });

        Console.WriteLine($"Window host finished after {timer.Elapsed.TotalSeconds:F1}s; completed={finished}.");
        return result == 0 && succeeded ? 0 : 1;
    }
}