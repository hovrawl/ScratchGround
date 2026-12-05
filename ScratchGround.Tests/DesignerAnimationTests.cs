using ScratchGround;
using ScratchGround.Designer;
using ScratchGround.Designer.Model;
using ScratchGround.Designer.Preview;
using ScratchGround.Designer.Runtime;

namespace ScratchGround.Tests;

public sealed class DesignerAnimationTests
{
    [Theory]
    [InlineData(EasingKind.Linear)]
    [InlineData(EasingKind.OutCubic)]
    [InlineData(EasingKind.InCubic)]
    [InlineData(EasingKind.OutBack)]
    [InlineData(EasingKind.OutBounce)]
    public void EasingCurvesMapZeroToZeroAndOneToOne(EasingKind kind)
    {
        Func<float, float> curve = PreviewAnimationEngine.ResolveEasing(kind);
        Assert.InRange(curve(0f), -0.001f, 0.001f);
        Assert.InRange(curve(1f), 0.999f, 1.001f);
        Assert.True(float.IsFinite(curve(0.5f)));
    }

    [Fact]
    public void LiveStateTransitionRetargetsMidFlightWithoutPositionalJumpAndSettlesToIdle()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        var runtime = new PreviewRuntimeState(doc);
        var engine = new PreviewAnimationEngine();

        engine.Reset(doc, runtime);
        Assert.False(engine.HasActiveAnimations);

        AnimationTrackSpec nudge = Assert.Single(doc.Animations, t => t.Id == "status-nudge");

        // Trigger statusMode = Running at t = 1.0s
        runtime.SetValue("statusMode", "Running");
        engine.SyncWithState(doc, runtime, nowSeconds: 1.0);
        Assert.True(engine.HasActiveAnimations);

        // Advance halfway (t = 1.15s)
        engine.Advance(doc, elapsedSeconds: 1.15, deltaSeconds: 0.15);
        var mid = engine.SampleTrack(nudge, runtime);
        Assert.True(mid.OffsetY < 0f && mid.OffsetY > -8f);

        // Flip back to Ready mid-flight at t = 1.15s: no positional jump at the exact retarget instant
        runtime.SetValue("statusMode", "Ready");
        engine.SyncWithState(doc, runtime, nowSeconds: 1.15);
        var immediatelyAfterFlip = engine.SampleTrack(nudge, runtime);
        Assert.Equal(mid.OffsetY, immediatelyAfterFlip.OffsetY, precision: 3);

        // Advance past duration -> settles back to 0 and HasActiveAnimations becomes false
        engine.Advance(doc, elapsedSeconds: 1.60, deltaSeconds: 0.45);
        Assert.False(engine.HasActiveAnimations);
        var settled = engine.SampleTrack(nudge, runtime);
        Assert.Equal(0f, settled.OffsetY, precision: 3);
    }

    [Fact]
    public void DeterministicScrubbingAppliesTranslateAndMapBoundsAndKeepsTimerIdle()
    {
        var measurer = new StubTextLayoutMeasurer();
        using var shellAdapter = new ClayLayoutAdapter(measurer);
        using var scene = new DesignerScene();

        // Open overlay so both base Translate track and overlay MapBounds track are active
        scene.RuntimeState.SetValue("menuOpen", "true");
        scene.AnimationEngine.SetScrubTime(0.0, scene.Document);
        Assert.False(scene.HasActiveAnimations);

        ElementFrame shell0 = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        _ = scene.PresentFrame(shell0);
        ArrangedElement statusAt0 = Assert.Single(scene.PreviewComposer.LastPreviewFrame!.Elements, e => e.Id == "status-card");
        ComposedOverlay menuAt0 = Assert.Single(scene.PreviewComposer.LastOverlays);
        float menuWidthAt0 = menuAt0.Frame.Elements[0].Bounds.Width;

        // Scrub to end (t = 0.30s)
        scene.AnimationEngine.SetScrubTime(0.30, scene.Document);
        Assert.False(scene.HasActiveAnimations);

        ElementFrame shellEnd = shellAdapter.Arrange(scene.Describe(false, measurer), 1280, 780);
        _ = scene.PresentFrame(shellEnd);
        ArrangedElement statusAtEnd = Assert.Single(scene.PreviewComposer.LastPreviewFrame!.Elements, e => e.Id == "status-card");
        ComposedOverlay menuAtEnd = Assert.Single(scene.PreviewComposer.LastOverlays);
        float menuWidthAtEnd = menuAtEnd.Frame.Elements[0].Bounds.Width;

        // status-card moved by -8 DIPs on Y
        Assert.Equal(statusAt0.Bounds.Y - 8f, statusAtEnd.Bounds.Y, precision: 2);
        // actions-menu scaled up from FromScaleX = 0.88 to 1.0
        Assert.True(menuWidthAtEnd > menuWidthAt0);
    }

    [Fact]
    public void PlayLoopAndPauseControlHasActiveAnimationsFlag()
    {
        SceneDocument doc = SampleScenes.CreateStarterScene();
        var engine = new PreviewAnimationEngine { Loop = false };

        Assert.False(engine.HasActiveAnimations);
        engine.Play(doc);
        Assert.True(engine.HasActiveAnimations);

        engine.Pause();
        Assert.False(engine.HasActiveAnimations);

        engine.Play(doc);
        engine.Advance(doc, elapsedSeconds: 1.0, deltaSeconds: 1.0);
        // Non-looping playback stops automatically at max duration
        Assert.False(engine.IsPlaying);
        Assert.False(engine.HasActiveAnimations);

        engine.Loop = true;
        engine.Play(doc);
        engine.Advance(doc, elapsedSeconds: 2.0, deltaSeconds: 1.0);
        Assert.True(engine.IsPlaying);
        Assert.True(engine.HasActiveAnimations);
    }

    private sealed class StubTextLayoutMeasurer : ITextLayoutMeasurer
    {
        public TextSize Measure(string text, TextStyle style) =>
            new(string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f, style.Size * 1.35f);

        public TextSize Measure(string text, TextStyle style, TextShape shape)
        {
            float rawWidth = string.IsNullOrEmpty(text) ? 0f : text.Length * style.Size * 0.55f;
            if (!shape.Wrap || !float.IsFinite(shape.MaxWidth) || shape.MaxWidth <= 0f)
            {
                return new TextSize(rawWidth, style.Size * 1.35f);
            }

            int lines = Math.Max(1, (int)Math.Ceiling(rawWidth / shape.MaxWidth));
            return new TextSize(Math.Min(rawWidth, shape.MaxWidth), lines * style.Size * 1.35f);
        }
    }
}
