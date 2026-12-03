using System;
using UnityEngine;

namespace ThighPhysicsController;

internal enum FleshFeelPreset
{
    Stable,
    Natural,
    Dance,
}

/// <summary>
/// User-facing tuning layer. It keeps the UI small while translating one
/// "softness" value into a coherent group of solver parameters.
/// </summary>
internal static class FleshTuning
{
    public static float GetStrength(ThighParams p)
    {
        float value = p.GamePhysics ? p.Chain.Weight : p.Weight;
        return FleshValue.Clamp(value, 0f, FleshParameterRanges.WeightMax, 0.7f);
    }

    public static void SetStrength(ThighParams p, float value)
    {
        value = FleshValue.Clamp(value, 0f, FleshParameterRanges.WeightMax, GetStrength(p));
        if (p.GamePhysics)
        {
            p.Chain.Weight = value;
        }
        else
        {
            p.Weight = value;
        }
    }

    public static float GetMotionTarget(ThighParams p)
    {
        return FleshValue.Clamp(p.MotionGain / 5f, 0f,
            FleshParameterRanges.TargetMax, 0.2f);
    }

    public static void SetMotionTarget(ThighParams p, float value)
    {
        p.MotionGain = FleshValue.Clamp(value, 0f, FleshParameterRanges.TargetMax,
            GetMotionTarget(p)) * 5f;
    }

    public static float GetSoftness(ThighParams p, FleshPartId part)
    {
        float inert = p.GamePhysics ? p.Chain.Inert : p.Thigh00.Inert;
        inert = FleshValue.Clamp(inert, 0f, 1.5f,
            p.GamePhysics ? 0.40f : 0.35f);
        if (p.GamePhysics)
        {
            // Old chain default (0.40) is the middle point; the user's tuned
            // thigh/arm value (0.80) is the soft endpoint.
            float chainSoftInert = SoftChainInert(part);
            if (inert <= 0.40f)
                return 0.5f * Mathf.InverseLerp(0.10f, 0.40f, inert);
            if (inert <= chainSoftInert)
                return 0.5f + 0.5f * Mathf.InverseLerp(0.40f, chainSoftInert, inert);
            return 1f + Mathf.InverseLerp(chainSoftInert, 1.5f, inert);
        }
        // The established spring value (0.35) is the middle point.
        float springSoftInert = SoftSpringInert(part);
        if (inert <= 0.35f)
            return 0.5f * Mathf.InverseLerp(0.15f, 0.35f, inert);
        if (inert <= springSoftInert)
            return 0.5f + 0.5f * Mathf.InverseLerp(0.35f, springSoftInert, inert);
        return 1f + Mathf.InverseLerp(springSoftInert, 1.5f, inert);
    }

    public static bool MatchesSoftnessCurve(ThighParams current, FleshPartId part, ThighParams preview)
    {
        preview.GamePhysics = current.GamePhysics;
        SetSoftness(preview, part, GetSoftness(current, part));
        const float tolerance = 0.0001f;
        if (current.GamePhysics)
            return Math.Abs(current.Chain.Damping - preview.Chain.Damping) < tolerance &&
                Math.Abs(current.Chain.Elasticity - preview.Chain.Elasticity) < tolerance &&
                Math.Abs(current.Chain.Stiffness - preview.Chain.Stiffness) < tolerance &&
                Math.Abs(current.Chain.Inert - preview.Chain.Inert) < tolerance &&
                Math.Abs(current.Chain.JitterFreq - preview.Chain.JitterFreq) < tolerance;
        return Math.Abs(current.Thigh00.Damping - preview.Thigh00.Damping) < tolerance &&
            Math.Abs(current.Thigh00.Elasticity - preview.Thigh00.Elasticity) < tolerance &&
            Math.Abs(current.Thigh00.Stiffness - preview.Thigh00.Stiffness) < tolerance &&
            Math.Abs(current.Thigh00.Inert - preview.Thigh00.Inert) < tolerance &&
            Math.Abs(current.JitterFreq - preview.JitterFreq) < tolerance &&
            Math.Abs(current.MotionSmooth - preview.MotionSmooth) < tolerance;
    }

    public static void SetSoftness(ThighParams p, FleshPartId part, float value)
    {
        float softness = FleshValue.Clamp(value, 0f, FleshParameterRanges.TargetMax,
            GetSoftness(p, part));
        if (p.GamePhysics)
        {
            ChainParams chain = p.Chain;
            if (softness <= 1f)
            {
                chain.Damping = Piecewise(softness, 0.55f, 0.30f, SoftChainDamping(part));
                chain.Elasticity = Piecewise(softness, 0.40f, 0.25f,
                    SoftChainElasticity(part));
                chain.Stiffness = Piecewise(softness, 0.98f, 0.90f,
                    SoftChainStiffness(part));
                chain.Inert = Piecewise(softness, 0.10f, 0.40f, SoftChainInert(part));
                chain.JitterFreq = Piecewise(softness, 1.50f, 1.00f,
                    SoftChainFrequency(part));
            }
            else
            {
                float extra = softness - 1f;
                chain.Damping = Mathf.Lerp(SoftChainDamping(part), 0.015f, extra);
                float softElasticity = SoftChainElasticity(part) * 0.55f;
                if (softElasticity < 0.02f)
                    softElasticity = 0.02f;
                float softStiffness = SoftChainStiffness(part) * 0.60f;
                if (softStiffness < 0.45f)
                    softStiffness = 0.45f;
                chain.Elasticity = Mathf.Lerp(SoftChainElasticity(part),
                    softElasticity, extra);
                chain.Stiffness = Mathf.Lerp(SoftChainStiffness(part),
                    softStiffness, extra);
                chain.Inert = Mathf.Lerp(SoftChainInert(part), 1.5f, extra);
                chain.JitterFreq = Mathf.Lerp(SoftChainFrequency(part), 0.05f, extra);
            }
            return;
        }

        ThighBoneParams spring = p.Thigh00;
        if (softness <= 1f)
        {
            spring.Damping = Piecewise(softness, 0.35f, 0.18f, 0.10f);
            spring.Elasticity = Piecewise(softness, 0.22f, 0.10f, 0.05f);
            spring.Stiffness = Piecewise(softness, 0.30f, 0.12f, 0.04f);
            spring.Inert = Piecewise(softness, 0.15f, 0.35f, SoftSpringInert(part));
        }
        else
        {
            float extra = softness - 1f;
            spring.Damping = Mathf.Lerp(0.10f, 0.04f, extra);
            spring.Elasticity = Mathf.Lerp(0.05f, 0.025f, extra);
            spring.Stiffness = Mathf.Lerp(0.04f, 0.015f, extra);
            spring.Inert = Mathf.Lerp(SoftSpringInert(part), 1.5f, extra);
        }
        // Preserve the softness curves stored by older cards and presets.
        p.JitterFreq = softness <= 1f
            ? Piecewise(softness, 1.00f, 1.00f, 0.60f)
            : Mathf.Lerp(0.60f, 0.35f, softness - 1f);
        p.MotionSmooth = softness <= 1f
            ? Piecewise(softness, 0.40f, 0.25f, 0.15f)
            : Mathf.Lerp(0.15f, 0.08f, softness - 1f);
    }

    public static ThighParams CreateFeelPreset(FleshPartId part, FleshFeelPreset preset)
    {
        ThighParams p = ThighParams.CreatePartDefaults(part);
        p.GamePhysics = preset != FleshFeelPreset.Stable;
        ApplyFeelPreset(p, part, preset);
        return p;
    }

    public static void ApplyFeelPreset(ThighParams p, FleshPartId part, FleshFeelPreset preset)
    {
        if (part == FleshPartId.Thigh)
            ApplyLevelTargets(p, part, Level(preset, 0.82f, 1.06f, 1.30f),
                Level(preset, 0.57f, 0.78f, 0.94f), Level(preset, 0.45f, 0.80f, 1.20f));
        else if (part == FleshPartId.Arm)
            ApplyLevelTargets(p, part, Level(preset, 0.60f, 0.78f, 0.98f),
                Level(preset, 0.48f, 0.65f, 0.82f), Level(preset, 0.35f, 0.58f, 0.85f));
        else
            ApplyLevelTargets(p, part, Level(preset, 0.62f, 0.76f, 0.91f),
                Level(preset, 0.46f, 0.62f, 0.77f), Level(preset, 0.50f, 0.78f, 1.12f));
        ApplyLevelAmplitudes(p, part, preset);
    }

    internal static float Level(FleshFeelPreset preset, float low, float medium, float high)
    {
        return preset == FleshFeelPreset.Stable ? low : preset == FleshFeelPreset.Natural ? medium : high;
    }

    /// <summary>Writes the same user-level target into both solver parameter sets.</summary>
    public static void ApplyLevelTargets(ThighParams p, FleshPartId part,
        float strength, float softness, float motion)
    {
        if (p == null)
            return;
        bool chainMode = p.GamePhysics;
        p.GamePhysics = false;
        SetStrength(p, strength);
        SetSoftness(p, part, softness);
        p.GamePhysics = true;
        SetStrength(p, strength);
        SetSoftness(p, part, softness);
        p.GamePhysics = chainMode;
        SetMotionTarget(p, motion);
    }

    /// <summary>
    /// Applies a visible low/medium/high range to both solver parameter sets.
    /// Solver mode and per-bone enable/axis choices remain independent, so changing
    /// mode after selecting a level does not lose that level's amplitude.
    /// </summary>
    public static void ApplyLevelAmplitudes(ThighParams p, FleshPartId part,
        FleshFeelPreset preset)
    {
        if (p == null)
            return;
        float scale = Level(preset, 0.68f, 1f, 1.28f);
        if (part == FleshPartId.Thigh)
        {
            SetAmps(p.Bones, 1.15f * scale, Level(preset, 0.28f, 0.40f, 0.50f), 0.43f * scale,
                Level(preset, 0.010f, 0.016f, 0.022f));
            SetAmps(p.ChainBones, 1.35f * scale, Level(preset, 0.32f, 0.44f, 0.50f), 0.60f * scale,
                Level(preset, 0.030f, 0.045f, 0.065f));
            p.Bones.Get(3).RotAmp = p.ChainBones.Get(3).RotAmp = Level(preset, 0.025f, 0.04f, 0.055f);
        }
        else if (part == FleshPartId.Arm)
        {
            SetAmps(p.Bones, 0.94f * scale, 0.34f * scale, 0.17f * scale, 0.02f);
            SetAmps(p.ChainBones, 0.85f * scale, 0.57f * scale, 0.38f * scale, 0.045f);
        }
        else
        {
            SetAmps(p.Bones, 0.85f * scale, 0.08f, 0.04f, 0.015f);
            SetAmps(p.ChainBones, 0.89f * scale, 0.12f, 0.07f, 0.025f);
        }
    }

    private static void SetAmps(ThighBoneAmounts values, float first, float second, float third, float last)
    {
        values.Get(0).Amp = first;
        values.Get(1).Amp = second;
        values.Get(2).Amp = third;
        values.Get(3).Amp = last;
    }

    private static float Piecewise(float value, float tight, float middle, float soft)
    {
        return value <= 0.5f
            ? Mathf.Lerp(tight, middle, value * 2f)
            : Mathf.Lerp(middle, soft, (value - 0.5f) * 2f);
    }

    private static float SoftChainDamping(FleshPartId part)
    {
        return part == FleshPartId.Thigh ? 0.04f : part == FleshPartId.Arm ? 0.05f : 0.12f;
    }

    private static float SoftChainElasticity(FleshPartId part)
    {
        return part == FleshPartId.Thigh ? 0.08f : part == FleshPartId.Arm ? 0.25f : 0.12f;
    }

    private static float SoftChainStiffness(FleshPartId part)
    {
        return part == FleshPartId.Thigh ? 0.85f : part == FleshPartId.Arm ? 0.90f : 0.88f;
    }

    private static float SoftChainInert(FleshPartId part)
    {
        return part == FleshPartId.Belly ? 0.65f : 0.80f;
    }

    private static float SoftSpringInert(FleshPartId part)
    {
        return part == FleshPartId.Belly ? 0.55f : 0.65f;
    }

    private static float SoftChainFrequency(FleshPartId part)
    {
        return part == FleshPartId.Thigh ? 0.30f : part == FleshPartId.Arm ? 0.15f : 0.50f;
    }
}
