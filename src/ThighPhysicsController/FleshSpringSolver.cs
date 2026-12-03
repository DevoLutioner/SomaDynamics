using UnityEngine;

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

    // Fixed 60 Hz damped oscillator in displacement from the animated thigh.
    // A change in bone velocity injects momentum. Holding a pose or moving at
    // constant velocity leaves the tissue free to overshoot and settle.
    internal static float ThighReturn(float elasticity, float stiffness, float frequency)
    {
        return (0.065f + 0.52f * Mathf.Clamp01(elasticity) + 0.11f * Mathf.Clamp01(stiffness))
            * (0.62f + 0.38f * FleshSolverMath.ChainReturnResponse(frequency));
    }

    internal static Vector3 StepThigh(Vector3 offset, ref Vector3 previous,
        Vector3 impulse, float retention, float restore, float limit)
    {
        Vector3 velocity = (offset - previous) * retention;
        previous = offset;
        return Vector3.ClampMagnitude(offset * (1f - restore) + velocity + impulse, limit);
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
