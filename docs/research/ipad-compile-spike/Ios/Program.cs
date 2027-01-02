using Foundation;
using IpadCompile;
using ScratchGround;
using ScratchGround.Kit;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

namespace IpadCompile
{
    [Register("AppDelegate")]
    public sealed class AppDelegate : UIApplicationDelegate
    {
        public override UISceneConfiguration GetConfiguration(UIApplication application, UISceneSession session, UISceneConnectionOptions options) =>
            new("Main", session.Role) { DelegateType = typeof(SceneDelegate) };
    }

    [Register("SceneDelegate")]
    public sealed class SceneDelegate : UIResponder, IUIWindowSceneDelegate
    {
        [Export("window")]
        public UIWindow? Window { get; set; }

        [Export("scene:willConnectToSession:options:")]
        public void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions options)
        {
            Window = new UIWindow((UIWindowScene)scene) { RootViewController = new PreviewController() };
            Window.MakeKeyAndVisible();
        }
    }

    /// <summary>The running app above, what the compiler says below. With the argument "bench" it only measures.</summary>
    public sealed class PreviewController : UIViewController
    {
        private readonly PreviewView preview = new() { AutoresizingMask = UIViewAutoresizing.FlexibleDimensions };
        private readonly UIView place = new() { TranslatesAutoresizingMaskIntoConstraints = false };
        private readonly UITextView told = new() { TranslatesAutoresizingMaskIntoConstraints = false, Editable = false };

        public override void ViewDidLoad()
        {
            base.ViewDidLoad();
            View!.BackgroundColor = UIColor.SystemBackground;
            told.Font = UIFont.GetMonospacedSystemFont(13, UIFontWeight.Regular);
            told.BackgroundColor = UIColor.SecondarySystemBackground;
            View.AddSubviews(place, told);
            place.AddSubview(preview);
            UILayoutGuide safe = View.SafeAreaLayoutGuide;
            NSLayoutConstraint.ActivateConstraints(
            [
                place.TopAnchor.ConstraintEqualTo(safe.TopAnchor), place.BottomAnchor.ConstraintEqualTo(told.TopAnchor),
                place.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor), place.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor),
                told.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor), told.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
                told.BottomAnchor.ConstraintEqualTo(View.BottomAnchor), told.HeightAnchor.ConstraintEqualTo(View.HeightAnchor, 0.3f),
            ]);

            string[] arguments = NSProcessInfo.ProcessInfo.Arguments; // .NET's own list is empty on iOS
            _ = Task.Run(async () =>
            {
                try
                {
                    Bench.SiteFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "site");
                    int follow = Array.IndexOf(arguments, "follow");
                    await (arguments.Contains("bench") ? Bench.RunAsync(Say, big: !arguments.Contains("small"))
                        : arguments.Contains("debug") ? DebugAsync()
                        : arguments.Contains("msbuild") ? Task.Run(MsBuild)
                        : WatchAsync(follow < 0 ? null : (arguments[follow + 1], arguments[follow + 2])));
                    Say("DONE");
                }
                catch (Exception error)
                {
                    Say($"THREW {error}");
                }
            });
        }

        private void Say(string line)
        {
            Console.WriteLine($"SPIKE {line}");
            InvokeOnMainThread(() => told.Text += line + "\n");
        }

        /// <summary>
        /// Builds and shows the sample, then follows what an agent does to it: on a GitHub branch, or in a folder the
        /// app watches, for a test that runs by itself. Whatever changes is compiled here and swapped in.
        /// </summary>
        private async Task WatchAsync((string Repository, string Branch)? github)
        {
            Compiler compiler = Toolchain.Create();
            Workspace work = github is null ? Bench.Embedded("sample") : new Workspace();
            var source = github is { } at
                ? new GitHubSource(new HttpClient(), "https://api.github.com", at.Repository, at.Branch,
                    path => path.StartsWith("docs/research/ipad-compile-spike/Sample/") && Path.GetExtension(path) is ".cs" or ".csproj" or ".props",
                    Environment.GetEnvironmentVariable("GITHUB_TOKEN"))
                : null;
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "work");
            Directory.CreateDirectory(folder);
            Say(github is null ? "watching a folder" : $"following {github.Value.Branch} on GitHub");
            bool first = true;
            for (int build = 0; ;)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                int changed = 0;
                try
                {
                    changed = source is null ? await ReadFolderAsync(work, folder) : await source.PullAsync(work) ?? 0;
                }
                catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
                {
                    Say($"GitHub didn't answer, asking again: {error.Message}");
                }

                if (changed == 0 && !(first && source is null))
                {
                    await Task.Delay(source is null ? 200 : 2000);
                    continue;
                }

                first = false;
                double pulled = clock.Elapsed.TotalMilliseconds;
                BuildResult result = await compiler.BuildAsync(work, Bench.SampleProject);
                Say($"build {++build}: {source?.Commit[..7]} {changed} files in {pulled:0} ms, {(result.Succeeded ? "built" : "failed")} in {result.Milliseconds["total"]:0} ms");
                foreach (Problem problem in result.Problems)
                {
                    Say(problem.ToString());
                }

                if (result.Succeeded)
                {
                    int number = build;
                    InvokeOnMainThread(() => Say(preview.Swap(PreviewLoader.Load(result, number))));
                }
            }
        }

        /// <summary>The same kind of project, built by MSBuild itself inside this app.</summary>
        private void MsBuild()
        {
            string folder = Path.Combine(Path.GetTempPath(), "sdk"), project = Path.Combine(Path.GetTempPath(), "project");
            var clock = System.Diagnostics.Stopwatch.StartNew();
            System.IO.Compression.ZipFile.ExtractToDirectory(NSBundle.MainBundle.PathForResource("sdk", "zip")!, folder, true);
            System.IO.Compression.ZipFile.ExtractToDirectory(NSBundle.MainBundle.PathForResource("project", "zip")!, project, true);
            Say($"msbuild, unpacked the SDK: {clock.ElapsedMilliseconds} ms");
            VendoredBuild.Measure(Directory.GetDirectories(Path.Combine(folder, "sdk"))[0], Path.Combine(project, "Sample.Data/Sample.Data.csproj"), Path.Combine(project, "Sample.Data/Errands.cs"), Say);
        }

        private static async Task<int> ReadFolderAsync(Workspace work, string folder)
        {
            int changed = 0;
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
            {
                string path = Path.GetRelativePath(folder, file), text = await File.ReadAllTextAsync(file);
                if (work.Files.GetValueOrDefault(path) != text)
                {
                    work.Set(path, text);
                    changed++;
                }
            }

            return changed;
        }

        /// <summary>
        /// Stops the running app at a line and keeps this app's own screen working meanwhile. Both are on the main
        /// thread, so the stop runs the main loop from inside itself until it is told to go on, as an alert does. The
        /// app's view is off the screen for that long: it would ask the stopped app for its next frame.
        /// </summary>
        private async Task DebugAsync()
        {
            Workspace work = Bench.Embedded("sample");
            Compiler compiler = Toolchain.Create(debuggable: true);
            BuildResult result = await compiler.BuildAsync(work, Bench.SampleProject);
            const string file = "docs/research/ipad-compile-spike/Sample/Sample.App/SampleApp.cs";
            int line = 1 + Array.FindIndex(work.Files[file].Split('\n'), text => text.Contains("KitListRow.Describe"));
            InvokeOnMainThread(() =>
            {
                int ticks = 0, stops = 0;
                NSTimer.CreateRepeatingScheduledTimer(0.1, _ => ticks++);
                Breakpoints.Stopped = stop =>
                {
                    string what = $"stopped at {Path.GetFileName(stop.File)}:{stop.Line}" + string.Concat(stop.Locals.Select(local => $"\n  {local.Name} = {Bench.Short(local.Value)}"));
                    Say(what);
                    var values = new UITextView(place.Bounds) { Text = what, Editable = false, Font = UIFont.GetMonospacedSystemFont(18, UIFontWeight.Regular) };
                    place.AddSubview(values);
                    preview.RemoveFromSuperview();
                    int before = ticks;
                    NSDate until = NSDate.FromTimeIntervalSinceNow(6);
                    while (NSDate.Now.Compare(until) == NSComparisonResult.Ascending)
                    {
                        NSRunLoop.Main.RunUntil(NSRunLoopMode.Default, NSDate.FromTimeIntervalSinceNow(0.05));
                    }

                    preview.Frame = place.Bounds;
                    place.AddSubview(preview);
                    values.RemoveFromSuperview();
                    Say($"going on after 6 s, in which this app's own timer ran {ticks - before} times");
                    return ++stops < 2 ? Breakpoints.Next.StepOver : Breakpoints.Next.Continue;
                };
                Breakpoints.Set(compiler.Places, [(file, line)]);
                Say(preview.Swap(PreviewLoader.Load(result, 1)));
            });
        }
    }

    public sealed class PreviewView() : IosUiView(new IosUiHostOptions { AspectRenderer = new KitAspectRenderer() })
    {
        private PreviewLoader.Loaded? running;

        public string Swap(PreviewLoader.Loaded next)
        {
            string said = "showing it";
            if (running?.App.SaveState() is { } state)
            {
                next.App.RestoreState(state);
                said = "showing it, with the last one's state";
            }

            next.App.Invalidate = Host.Invalidate;
            running?.Context.Unload();
            running = next;
            Host.Invalidate();
            return said;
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

        protected override ElementFrame PresentFrame(ElementFrame arranged) => running?.App.PresentFrame(arranged) ?? arranged;
        protected override void OnActivate(ArrangedElement element) => running?.App.OnActivate(element);
        protected override bool OnInput(UiInputEvent input) => running?.App.OnInput(input) ?? false;
        protected override bool HasActiveAnimations() => running?.App.HasActiveAnimations() ?? false;
        protected override void AdvanceAnimations(double elapsed, double delta) => running?.App.AdvanceAnimations(elapsed, delta);
    }
}
