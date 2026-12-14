namespace ScratchGround.Emoter.Ui;

/// <summary>
/// Underdamped 2D spring for the emoji grid's active selection highlight.
/// Produces a snappy, slightly overshooting "jumpy slide" with subtle elastic squash-and-stretch
/// and an upward hop during horizontal transitions.
/// </summary>
internal sealed class SelectionHighlightSpring
{
    private const float Stiffness = 440f;
    private const float Damping = 25f;
    private const float PositionEpsilon = 0.15f;
    private const float VelocityEpsilon = 1.0f;
    private const float MaxSubStepSeconds = 1f / 120f;
    private const float MaxVerticalJumpDips = 114f;

    public float CurrentX { get; private set; }

    public float CurrentY { get; private set; }

    public float TargetX { get; private set; }

    public float TargetY { get; private set; }

    public float VelocityX { get; private set; }

    public float VelocityY { get; private set; }

    public bool HasTarget { get; private set; }

    public bool IsAnimating =>
        HasTarget &&
        (MathF.Abs(TargetX - CurrentX) > PositionEpsilon ||
         MathF.Abs(TargetY - CurrentY) > PositionEpsilon ||
         MathF.Abs(VelocityX) > VelocityEpsilon ||
         MathF.Abs(VelocityY) > VelocityEpsilon);

    public void Reset()
    {
        HasTarget = false;
        CurrentX = 0f;
        CurrentY = 0f;
        TargetX = 0f;
        TargetY = 0f;
        VelocityX = 0f;
        VelocityY = 0f;
    }

    public void SetTarget(float x, float y, bool animate = true)
    {
        if (!animate || !HasTarget)
        {
            HasTarget = true;
            CurrentX = x;
            CurrentY = y;
            TargetX = x;
            TargetY = y;
            VelocityX = 0f;
            VelocityY = 0f;
            return;
        }

        if (MathF.Abs(TargetX - x) < 0.001f && MathF.Abs(TargetY - y) < 0.001f)
        {
            return;
        }

        float verticalDelta = y - CurrentY;
        if (MathF.Abs(verticalDelta) > MaxVerticalJumpDips)
        {
            CurrentY = y - MathF.Sign(verticalDelta) * MaxVerticalJumpDips;
            VelocityY = 0f;
        }

        TargetX = x;
        TargetY = y;
    }

    public bool Advance(double deltaSeconds)
    {
        if (!HasTarget)
        {
            return false;
        }

        if (!IsAnimating)
        {
            bool snapped = CurrentX != TargetX || CurrentY != TargetY || VelocityX != 0f || VelocityY != 0f;
            CurrentX = TargetX;
            CurrentY = TargetY;
            VelocityX = 0f;
            VelocityY = 0f;
            return snapped;
        }

        float remaining = (float)Math.Clamp(deltaSeconds, 0.0, 0.05);
        while (remaining > 0f)
        {
            float dt = MathF.Min(remaining, MaxSubStepSeconds);
            remaining -= dt;

            float ax = (TargetX - CurrentX) * Stiffness - VelocityX * Damping;
            float ay = (TargetY - CurrentY) * Stiffness - VelocityY * Damping;

            VelocityX += ax * dt;
            VelocityY += ay * dt;
            CurrentX += VelocityX * dt;
            CurrentY += VelocityY * dt;
        }

        if (!IsAnimating)
        {
            CurrentX = TargetX;
            CurrentY = TargetY;
            VelocityX = 0f;
            VelocityY = 0f;
        }

        return true;
    }

    public DrawRect GetPresentedRect(float originX, float originY, float cellWidth, float cellHeight)
    {
        float absVx = MathF.Abs(VelocityX);
        float absVy = MathF.Abs(VelocityY);
        float stretchX = Math.Clamp(absVx * 0.007f - absVy * 0.0035f, -2.5f, 4.5f);
        float stretchY = Math.Clamp(absVy * 0.007f - absVx * 0.0035f, -2.5f, 4.5f);
        float hopY = -Math.Clamp(absVx * 0.005f, 0f, 3f);

        float width = MathF.Max(4f, cellWidth + stretchX);
        float height = MathF.Max(4f, cellHeight + stretchY);
        return new DrawRect(
            originX + CurrentX - stretchX * 0.5f,
            originY + CurrentY - stretchY * 0.5f + hopY,
            width,
            height);
    }
}
