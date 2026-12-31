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

        protected override void Describe(UiBuilder ui, ITextLayoutMeasurer layout) => scene.Describe(ui);

        protected override void OnActivate(ArrangedElement element) => scene.Pressed++;

        protected override bool HasActiveAnimations() => true;

        protected override void AdvanceAnimations(double elapsedSeconds, double deltaSeconds) => scene.Seconds = elapsedSeconds;
    }
}
