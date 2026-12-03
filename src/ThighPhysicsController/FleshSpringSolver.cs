namespace ThighPhysicsController;

/// <summary>Shared scalar policy for spring integration and bone writes.</summary>
internal static class FleshSpringSolver
{
    /// <summary>
    /// Preserve the belly's reference response at its default 0.25 output amplitude.
    /// Per-bone output limits still bound the final displacement.
    /// </summary>
    public static float PartDriveScale(FleshPartId part)
    {
        if (part == FleshPartId.Belly)
            return 4f;
        return 1f;
    }

    /// <summary>
    /// Converts the user-facing damping strength into a frame-rate-independent
    /// velocity retention. Preserve the full 0..1 damping range: the previous
    /// 0.20 cap made every tighter value behave identically and allowed the hard
    /// end of the simple softness control to ring more than the middle.
    /// </summary>
    public static float VelocityRetention(float damping, float dt)
    {
        damping = FleshValue.Clamp(damping, 0f, 1f, 0.18f);
        return 1f - FleshSolverMath.AdjustPerFrameRate(damping, dt);
    }
}
