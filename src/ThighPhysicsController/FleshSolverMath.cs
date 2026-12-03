using UnityEngine;
using System;

namespace ThighPhysicsController;

/// <summary>Shared, side-effect-free scalar mappings used by both solvers.</summary>
internal static class FleshSolverMath
{
    public const float ChainTeleportDistance = 0.08f;
    public const float ChainTeleportAngle = 35f;
    // cf_s_waist01 normally rests at local zero. These limits leave room for the
    // high preset while preventing millimetre-sized late writes from accumulating
    // into an indefinitely long abdomen.
    public const float BellyBaseDriftLimit = 0.02f;
    public const float BellyTotalOffsetLimit = 0.045f;

    /// <summary>Maps Quaternion.ToAngleAxis output to a signed shortest-path angle.</summary>
    public static float NormalizeSignedAngle(float angle)
    {
        if (float.IsNaN(angle) || float.IsInfinity(angle))
        {
            return 0f;
        }
        angle %= 360f;
        if (angle > 180f)
        {
            angle -= 360f;
        }
        else if (angle < -180f)
        {
            angle += 360f;
        }
        return angle;
    }

    public static bool IsPoseCut(Vector3 delta, Vector3 lastVelocity, float dt, float threshold)
    {
        float squared = delta.sqrMagnitude;
        if (!FleshValue.IsFinite(squared)) return true;
        if (squared <= threshold * threshold) return false;
        // A long frame of established fast animation may travel farther than a
        // cut threshold. Keep abrupt starts, direction changes and large jumps protected.
        if (dt <= 1f / 60f || squared > 16f * threshold * threshold) return true;
        return (delta - lastVelocity * dt).sqrMagnitude > threshold * threshold;
    }

    public static Vector3 ClampBellyBase(Vector3 stableBase, Vector3 candidate)
    {
        return stableBase + Vector3.ClampMagnitude(candidate - stableBase,
            BellyBaseDriftLimit);
    }

    public static Vector3 ClampBellyLocal(Vector3 stableBase, Vector3 candidate)
    {
        return stableBase + Vector3.ClampMagnitude(candidate - stableBase,
            BellyTotalOffsetLimit);
    }

    /// <summary>
    /// Chain rotation must yield only for the intersection of active Timeline
    /// playback and a live character constraint. Either condition alone is safe.
    /// </summary>
    public static bool ShouldYieldConstraintRotation(bool timelinePlaying,
        bool activeCharacterConstraint)
    {
        return timelinePlaying && activeCharacterConstraint;
    }

    public static bool ShouldUseTimelineSpringFallback(bool fallbackEnabled,
        bool chainSelected, bool timelinePlaying)
    {
        return fallbackEnabled && chainSelected && timelinePlaying;
    }

    public static float DanceResponseScale(float gain, float weight, float inert)
    {
        gain = FleshValue.Clamp(gain, 0f, FleshParameterRanges.MotionGainMax, 1f);
        weight = FleshValue.Clamp(weight, 0f, FleshParameterRanges.WeightMax, 0.7f);
        inert = FleshValue.Clamp(inert, 0f, 1.5f, 0.4f);
        return gain * (weight / 0.8f) * ((0.25f + inert) / 0.6f);
    }

    /// <summary>
    /// Converts the legacy chain frequency control into a bounded return-force
    /// response. The old linear multiplication made low-frequency presets lose
    /// most of their stiffness (the default thigh used only 20% of it). A square
    /// root curve keeps low frequencies useful and the enhanced range distinct.
    /// The final constraint strengths are bounded after applying stiffness or elasticity.
    /// </summary>
    public static float ChainReturnResponse(float frequency)
    {
        frequency = FleshValue.Clamp(frequency, 0f,
            FleshParameterRanges.JitterFrequencyMax, 1f);
        return (float)Math.Sqrt(frequency);
    }

    public static float TargetRangeScale(float strength, float motionTarget)
    {
        strength = FleshValue.Clamp(strength, 0f, FleshParameterRanges.TargetMax, 0.7f);
        motionTarget = FleshValue.Clamp(motionTarget, 0f,
            FleshParameterRanges.TargetMax, 0.2f);
        float naturalBlend = Mathf.Clamp01(strength) * 0.55f +
                             Mathf.Clamp01(motionTarget) * 0.45f;
        float naturalRange = Mathf.Lerp(0.85f, 1.35f, naturalBlend);
        float strengthExtra = strength > 1f ? strength - 1f : 0f;
        float motionExtra = motionTarget > 1f ? motionTarget - 1f : 0f;
        float extra = Mathf.Clamp01(strengthExtra * 0.55f + motionExtra * 0.45f);
        return Mathf.Lerp(naturalRange, 2f, extra);
    }

    // Belly excursions have little physical travel. Use a soft knee so that
    // raising response keeps changing dance accents instead of flattening them.
    public static float BellyDrive(float gain)
    {
        gain = FleshValue.Clamp(gain, 0f, FleshParameterRanges.MotionGainMax, 1f);
        if (gain <= 1f) return gain;
        float extra = gain - 1f;
        return 1f + extra / (1f + 0.22f * extra);
    }

    // Two fixed-step poles pass the broad torso accent and attenuate the fast
    // alternating inputs that appear between closely spaced VMD keys.
    public static Vector3 FilterBellyOutput(ref Vector3 first, Vector3 previous, Vector3 target)
    {
        first = Vector3.Lerp(first, target, 0.32f);
        return Vector3.Lerp(previous, first, 0.32f);
    }

    public static float BellyLocalTravel(float strength, float amplitude, float motion)
    {
        // cf_s_waist01 is a short abdominal deformation bone. Its displacement
        // limit belongs in rig-local units so character and Studio scale cancel.
        float boneScale = amplitude / (0.5f + 0.5f * amplitude);
        return Mathf.Min(BellyTotalOffsetLimit, (0.0035f + 0.0065f * motion) * strength * boneScale);
    }

    public static Vector3 LimitBellyMotion(Vector3 offset, float limit)
    {
        float knee = limit * 0.5f;
        float length = offset.magnitude;
        if (length <= knee || knee <= 0f) return knee > 0f ? offset : Vector3.zero;
        float excess = length - knee;
        return offset * ((knee + excess / (1f + excess / knee)) / length);
    }

    public static float SingleParticleReturnStrength(ChainParams parameters)
    {
        float jitterResponse = ChainReturnResponse(parameters.JitterFreq);
        float elasticity = FleshValue.Clamp(parameters.Elasticity, 0f, 1f, 0.25f);
        float stiffness = FleshValue.Clamp(parameters.Stiffness, 0f, 1f, 0.9f);
        return Mathf.Clamp01((elasticity * 0.75f + stiffness * 0.10f) * jitterResponse);
    }

    public static float AdjustPerFrameRate(float referenceStrength, float dt)
    {
        referenceStrength = FleshValue.Clamp(referenceStrength, 0f, 1f, 0f);
        dt = FleshValue.Clamp(dt, 1f / 240f, 0.05f, 1f / 60f);
        double referenceSteps = dt * 60d;
        return 1f - (float)Math.Pow(1f - referenceStrength, referenceSteps);
    }
}
