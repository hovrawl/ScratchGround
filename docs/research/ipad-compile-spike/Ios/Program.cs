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
        private readonly PreviewView preview = new() { TranslatesAutoresizingMaskIntoConstraints = false };
        private readonly UITextView told = new() { TranslatesAutoresizingMaskIntoConstraints = false, Editable = false };

        public override void ViewDidLoad()
        {
            base.ViewDidLoad();
            View!.BackgroundColor = UIColor.SystemBackground;
            told.Font = UIFont.GetMonospacedSystemFont(13, UIFontWeight.Regular);
            told.BackgroundColor = UIColor.SecondarySystemBackground;
            View.AddSubviews(preview, told);
            UILayoutGuide safe = View.SafeAreaLayoutGuide;
            NSLayoutConstraint.ActivateConstraints(
            [
                preview.TopAnchor.ConstraintEqualTo(safe.TopAnchor), preview.BottomAnchor.ConstraintEqualTo(told.TopAnchor),
                preview.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor), preview.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor),
                told.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor), told.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
                told.BottomAnchor.ConstraintEqualTo(View.BottomAnchor), told.HeightAnchor.ConstraintEqualTo(View.HeightAnchor, 0.3f),
            ]);

            string[] arguments = Environment.GetCommandLineArgs();
            _ = Task.Run(async () =>
            {
                try
                {
                    await (arguments.Contains("bench") ? Bench.RunAsync(Say) : WatchAsync());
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
        /// Builds and shows the sample, then follows a folder: whatever changes there is compiled and swapped in. The
        /// folder is the app's own Documents/work, standing in for what a fetch from GitHub would write.
        /// </summary>
        private async Task WatchAsync()
        {
            Compiler compiler = Toolchain.Create();
            Workspace sample = Bench.Embedded("sample");
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "work");
            Directory.CreateDirectory(folder);
            Say($"watching {folder}");
            bool first = true;
            for (int build = 0; ;)
            {
                bool changed = first;
                foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                {
                    string path = Path.GetRelativePath(folder, file), text = await File.ReadAllTextAsync(file);
                    if (sample.Files.GetValueOrDefault(path) != text)
                    {
                        sample.Set(path, text);
                        changed = true;
                    }
                }

                first = false;
                if (!changed)
                {
                    await Task.Delay(200);
                    continue;
                }

                BuildResult result = await compiler.BuildAsync(sample, Bench.SampleProject);
                Say($"build {++build}: {(result.Succeeded ? "built" : "failed")} in {result.Milliseconds["total"]:0} ms");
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
