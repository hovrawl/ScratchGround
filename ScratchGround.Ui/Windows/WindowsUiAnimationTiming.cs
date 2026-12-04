namespace ScratchGround;

internal sealed class WindowsUiAnimationTiming
{
    private double previousElapsedSeconds;
    private bool started;

    internal void Start(double elapsedSeconds)
    {
        previousElapsedSeconds = elapsedSeconds;
        started = true;
    }

    internal (double ElapsedSeconds, double DeltaSeconds) Sample(double elapsedSeconds)
    {
        if (!started)
        {
            throw new InvalidOperationException("Animation timing must be started before sampling a frame.");
        }

        double deltaSeconds = elapsedSeconds - previousElapsedSeconds;
        previousElapsedSeconds = elapsedSeconds;
        return (elapsedSeconds, deltaSeconds);
    }
}