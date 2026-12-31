using Foundation;
using ScratchGround.IosCheck;
using UIKit;

UIApplication.Main(args, null, typeof(AppDelegate));

namespace ScratchGround.IosCheck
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
            Window = new UIWindow((UIWindowScene)scene) { RootViewController = new CheckController() };
            Window.MakeKeyAndVisible();
        }
    }

    /// <summary>The check view inside the safe area, over a plain colour that shows the view is see-through.</summary>
    public sealed class CheckController : UIViewController
    {
        public override void ViewDidLoad()
        {
            base.ViewDidLoad();
            View!.BackgroundColor = UIColor.FromRGB(0x8c, 0xaa, 0xc6);
            var check = new CheckView { TranslatesAutoresizingMaskIntoConstraints = false };
            check.Tell();
            View.AddSubview(check);
            UILayoutGuide safe = View.SafeAreaLayoutGuide;
            NSLayoutConstraint.ActivateConstraints(
            [
                check.TopAnchor.ConstraintEqualTo(safe.TopAnchor), check.BottomAnchor.ConstraintEqualTo(safe.BottomAnchor),
                check.LeadingAnchor.ConstraintEqualTo(safe.LeadingAnchor), check.TrailingAnchor.ConstraintEqualTo(safe.TrailingAnchor),
            ]);
        }
    }

    public sealed class CheckView() : IosUiView(new IosUiHostOptions { AspectRenderer = new CheckAspects(), MultiTouch = true })
    {
        private readonly CheckScene scene = new();
        private readonly HashSet<int> down = [];
        private int frames, most;
        private bool moved;

        /// <summary>Tells Fingers, the UI test beside this app, which touches arrived.</summary>
        public void Tell()
        {
            IsAccessibilityElement = true;
            AccessibilityIdentifier = "check";
            AccessibilityValue = $"taps {scene.Pressed}, fingers {most}, moved {(moved ? "yes" : "no")}";
        }

        protected override bool OnInput(UiInputEvent input)
        {
            switch (input.Kind)
            {
                case UiInputKind.PointerDown:
                    down.Add(input.PointerId);
                    most = Math.Max(most, down.Count);
                    break;
                case UiInputKind.PointerMoved:
                    moved = true;
                    break;
                case UiInputKind.PointerUp or UiInputKind.PointerCaptureLost:
                    down.Remove(input.PointerId);
                    break;
            }

            Tell();
            return false;
        }

        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui);

        protected override void OnActivate(ArrangedElement element)
        {
            scene.Pressed++;
            Tell();
        }

        // Half a minute shows that it moves, and doesn't keep a build machine busy.
        protected override bool HasActiveAnimations() => scene.Seconds < 30;

        protected override void OnStarted() => Console.WriteLine($"First frame after {Host.NowSeconds:0.000} s, {Host.Width} by {Host.Height} at {Host.PixelsPerDip}x");

        protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds)
        {
            scene.Seconds = elapsedSeconds;
            if (++frames % 60 == 0)
            {
                Console.WriteLine($"{frames} frames after {elapsedSeconds:0.0} s, {Environment.WorkingSet / 1048576} MB");
            }
        }
    }
}
