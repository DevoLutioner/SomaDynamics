using System;
using System.Collections.Generic;
using ExtensibleSaveFormat;
using ThighPhysicsController;

internal static class Program
{
    private const float Epsilon = 0.0001f;
    private static int _assertions;

    private static int Main()
    {
        try
        {
            TestDefaultBaselines();
            TestNativeBodyDefaults();
            TestNativeBodyTargets();
            TestNativeBustProfilePersistence();
            TestStrengthRoundTrip();
            TestSoftnessRoundTripAndMonotonicity();
            TestFeelPresets();
            TestFiniteValueBoundary();
            TestSolverScalarMath();
            TestChainFrameScalars();
            TestFixedSamples();
            TestThighBodySpace();
            TestEffectiveEditorValues();
            TestIndependentObjects();
            TestCardBoundsAndDeadKeys();
            Console.WriteLine("PASS ParameterModel.Tests (" + _assertions + " assertions)");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL ParameterModel.Tests: " + ex.Message);
            return 1;
        }
    }

    private static void TestDefaultBaselines()
    {
        Equal(61, ThighParams.DataVersion, "data version");
        AssertBaseline(FleshPartId.Thigh, 0.90f, 0.04f, 0.08f, 0.85f, 0.80f, 0.30f,
            new[] { 1f, 0.8f, 0.3f, 0.3f });
        AssertBaseline(FleshPartId.Arm, 0.70f, 0.05f, 0.25f, 0.90f, 0.80f, 0.15f,
            new[] { 2f, 0.6f, 0.6f, 0.072f });
        AssertBaseline(FleshPartId.Belly, 0.70f, 0.30f, 0.25f, 0.90f, 0.40f, 1.00f,
            new[] { 0.25f, 0.20f, 0.125f, 0.03f });
    }

    private static void TestNativeBodyDefaults()
    {
        foreach (FleshPartId part in new[] { FleshPartId.Breast, FleshPartId.Butt })
        {
            NativeBodyParams value = NativeBodyParams.CreateDefault(part);
            True(value.Enabled, part + " native enabled");
            Near(0.5f, value.Strength, part + " BPC Soft target strength midpoint");
            Near(0.75f, value.Softness, part + " BPC Soft softness pivot");
            Near(0.5f, value.MotionResponse, part + " BPC Soft motion midpoint");
            Near(0f, value.Gravity, part + " BPC Soft gravity");
            PluginData card = new PluginData();
            NativeBodyParams.WritePart(card.data, "native_", value);
            True(!card.data.ContainsKey("native_springMode"),
                part + " removed spring mode is not serialized");
            True(!card.data.ContainsKey("native_spring_enabled"),
                part + " removed spring parameters are not serialized");
            card.data["native_strength"] = 7f;
            card.data["native_softness"] = -2f;
            card.data["native_response"] = float.NaN;
            card.data["native_gravity"] = 9f;
            NativeBodyParams loaded = NativeBodyParams.CreateDefault(part);
            NativeBodyParams.ReadPart(card.data, "native_", loaded);
            Near(2f, loaded.Strength, part + " strength clamp");
            Near(0f, loaded.Softness, part + " softness clamp");
            Near(0.5f, loaded.MotionResponse, part + " response finite fallback");
            Near(0.003f, loaded.Gravity, part + " gravity clamp");
        }
    }

    private static void TestNativeBustProfilePersistence()
    {
        NativeBustProfile profile = new NativeBustProfile();
        profile.Bra[3].AdvancedOverride = true;
        profile.Bra[3].Bone1.Set(false, 0.11f, 0.22f, 0.33f, 0.44f);
        profile.Tops[5].Softness = 0.91f;
        PluginData card = new PluginData();
        NativeBustProfile.Write(card.data, "breast_", profile);
        NativeBustProfile loaded = new NativeBustProfile();
        NativeBustProfile.Read(card.data, "breast_", loaded, 61);
        True(loaded.Bra[3].AdvancedOverride, "bust advanced override persisted");
        True(!loaded.Bra[3].Bone1.IsRotationCalc, "bust rotation flag persisted");
        Near(0.11f, loaded.Bra[3].Bone1.Damping, "bust damping persisted");
        Near(0.22f, loaded.Bra[3].Bone1.Elasticity, "bust elasticity persisted");
        Near(0.33f, loaded.Bra[3].Bone1.Stiffness, "bust stiffness persisted");
        Near(0.44f, loaded.Bra[3].Bone1.Inert, "bust inert persisted");
        Near(0.91f, loaded.Tops[5].Softness, "tops coordinate persisted");
        Near(0.75f, loaded.Tops[4].Softness, "coordinate slots stay independent");

        NativeBodyParams source = NativeBodyParams.CreateDefault(FleshPartId.Breast);
        profile.SetAll(source);
        profile.Bra[0].Bone1.Damping = 0.99f;
        Near(0.05f, profile.Bra[1].Bone1.Damping, "set-all uses deep clones");
        Near(0.05f, profile.Naked.Bone1.Damping, "naked state clone is independent");

        PluginData legacy = new PluginData();
        legacy.data["breast_softness"] = 0.42f;
        NativeBustProfile migrated = new NativeBustProfile();
        NativeBustProfile.Read(legacy.data, "breast_", migrated, 57);
        Near(0.42f, migrated.Naked.Softness, "legacy naked migration");
        Near(0.42f, migrated.Bra[6].Softness, "legacy bra migration");
        Near(0.42f, migrated.Tops[6].Softness, "legacy tops migration");
        Near(0.5f, migrated.Naked.Strength,
            "missing legacy strength keeps current midpoint");
        Near(0.5f, migrated.Naked.MotionResponse,
            "missing legacy motion keeps current midpoint");

        Dictionary<string, object> v58 = new Dictionary<string, object>();
        v58["native_strength"] = 1f;
        v58["native_response"] = 0f;
        NativeBodyParams targetMigrated = NativeBodyParams.CreateDefault(FleshPartId.Butt);
        NativeBodyParams.ReadPart(v58, "native_", targetMigrated, 58);
        Near(0.5f, targetMigrated.Strength, "v58 BPC baseline becomes target midpoint");
        Near(1f, targetMigrated.MotionResponse,
            "v58 low inert request becomes high visible motion target");
        True(NativeBodyTuning.NormalizeBoneName("cf_j_siri_R_01") == "cf_j_siri_L_01",
            "right butt embedded side marker normalizes like BPC");
        True(NativeBodyTuning.NormalizeBoneName("cf_d_siri01_R") == "cf_d_siri01_L",
            "right butt suffix side marker normalizes like BPC");

        float damping = 0.05f;
        float elasticity = 0.08f;
        float stiffness = 0.07f;
        NativeBodyTuning.ApplyStrengthTarget(ref damping, ref elasticity, ref stiffness, 0.5f);
        Near(0.05f, damping, "native target midpoint preserves BPC damping");
        Near(0.08f, elasticity, "native target midpoint preserves BPC elasticity");
        Near(0.07f, stiffness, "native target midpoint preserves BPC stiffness");
        Near(1f, NativeBodyTuning.MotionDrive(0.5f), "midpoint preserves native drive");
        Near(0f, NativeBodyTuning.MotionDrive(0f), "zero carries the root motion");
        True(NativeBodyTuning.MotionDrive(2f) > NativeBodyTuning.MotionDrive(1f), "high response increases native drive");

        Near(0f, NativeBodyTuning.BustMotionDrive(0f), "zero bust response");
        Near(NativeBodyTuning.MotionDrive(0.84f), NativeBodyTuning.BustMotionDrive(0.84f), "medium bust drive");
        float previousDrive = 0f;
        for (int i = 1; i <= 80; i++)
        {
            float drive = NativeBodyTuning.BustMotionDrive(i / 40f);
            True(drive > previousDrive && drive < 1.75f, "progressive bust gain " + i);
            previousDrive = drive;
        }
        float softAtOne = NativeBodyTuning.TuneSoftness(0.1f, 1f, 1.7f, 0.7f);
        float softAtTwo = NativeBodyTuning.TuneSoftness(0.1f, 2f, 1.7f, 0.7f);
        LessOrEqual(softAtTwo, softAtOne,
            "enhanced native softness continues beyond natural maximum");
        var native = NativeBodyTuning.CreateFeelPreset(FleshPartId.Breast, FleshFeelPreset.Dance);
        var atDefault = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 1);
        native.MotionResponse = 2f;
        var atHigh = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 1);
        Near(atDefault.Damping, atHigh.Damping, "native response preserves damping");
        Near(atDefault.Elasticity, atHigh.Elasticity, "native response preserves return frequency");
        var baseBone = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 0);
        var tip = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 2);
        True(baseBone.Damping >= 0.23f && baseBone.Damping > atHigh.Damping &&
            atHigh.Damping > tip.Damping && tip.Damping >= 0.10f, "chest base stays supported while the tip rebounds");
        native.Softness = 2f;
        var softMid = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 1);
        var softEnd = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 2);
        True(softMid.Damping > softEnd.Damping && softEnd.Damping >= 0.12f &&
            softEnd.Elasticity >= 0.05f && softEnd.Elasticity < softMid.Elasticity &&
            softEnd.Inert < softMid.Inert, "maximum softness has distinct, bounded middle and terminal response");
        for (int wear = 0; wear < 3; ++wear)
        {
            NativeBodyTuning.ApplyFeelPreset(native, FleshPartId.Breast, FleshFeelPreset.Natural, wear);
            Near(native.MotionResponse, NativeBodyTuning.MediumBustResponse(wear), "restore current medium response");
            var mid = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 1);
            var end = NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 2);
            True(mid.Inert > end.Inert && mid.Elasticity > end.Elasticity && mid.Damping > end.Damping,
                "medium bust motion has separate follow-through for wear " + wear);
            native.Gravity = -0.00025f;
            Near(NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 1).Elasticity,
                NativeBodyTuning.EffectiveBone(native, FleshPartId.Breast, 2).Elasticity,
                "custom gravity preserves terminal static balance");
            native.Gravity = 0f;
        }
        profile.Bra[6].AdvancedOverride = true;
        profile.SetTargetsAll(1f, 1f, 1.5f, false, false, true);
        True(profile.Bra[6].AdvancedOverride, "global MMD response preserves raw bone ownership");
        Near(1.5f, profile.Bra[6].MotionResponse, "global MMD response reaches raw outfit slots");
    }

    private static void TestNativeBodyTargets()
    {
        foreach (FleshPartId part in new[] { FleshPartId.Breast, FleshPartId.Butt })
        {
            NativeBodyParams value = NativeBodyParams.CreateDefault(part);
            NativeBodyTuning.SetTargets(value, part, 2f, 2f, 2f);
            Near(2f, value.Strength, part + " enhanced strength target persists");
            Near(2f, value.Softness, part + " enhanced softness target persists");
            Near(2f, value.MotionResponse, part + " enhanced motion target persists");
            True(!value.AdvancedOverride,
                part + " target controls select recommended native mapping");
        }
    }

    private static void AssertBaseline(FleshPartId part, float weight, float damping,
        float elasticity, float stiffness, float inert, float frequency, float[] amps)
    {
        ThighParams p = ThighParams.CreatePartDefaults(part);
        True(p.Enabled, part + " enabled");
        True(p.GamePhysics, part + " defaults to chain");
        Near(weight, p.Chain.Weight, part + " weight");
        Near(damping, p.Chain.Damping, part + " damping");
        Near(elasticity, p.Chain.Elasticity, part + " elasticity");
        Near(stiffness, p.Chain.Stiffness, part + " stiffness");
        Near(inert, p.Chain.Inert, part + " inert");
        Near(frequency, p.Chain.JitterFreq, part + " frequency");
        for (int i = 0; i < amps.Length; i++)
        {
            Near(amps[i], p.ChainBones.Get(i).Amp, part + " amp " + i);
        }
        Near(part == FleshPartId.Thigh ? 0.8f : 0.7f, p.Weight, part + " spring weight");
        Near(0.18f, p.Thigh00.Damping, part + " spring damping");
        Near(0.10f, p.Thigh00.Elasticity, part + " spring elasticity");
        Near(0.12f, p.Thigh00.Stiffness, part + " spring stiffness");
        Near(0.35f, p.Thigh00.Inert, part + " spring inert");
        p.GamePhysics = false;
        Near(0.5f, FleshTuning.GetSoftness(p, part), part + " spring natural softness");
        p.GamePhysics = true;
    }

    private static void TestStrengthRoundTrip()
    {
        foreach (bool chain in new[] { false, true })
        {
            ThighParams p = ThighParams.CreateDefault();
            p.GamePhysics = chain;
            FleshTuning.SetStrength(p, 0.63f);
            Near(0.63f, FleshTuning.GetStrength(p), "strength round trip " + chain);
            FleshTuning.SetStrength(p, 4f);
            Near(2f, FleshTuning.GetStrength(p), "strength upper clamp " + chain);
            FleshTuning.SetStrength(p, -1f);
            Near(0f, FleshTuning.GetStrength(p), "strength lower clamp " + chain);
            FleshTuning.SetMotionTarget(p, 0.63f);
            Near(0.63f, FleshTuning.GetMotionTarget(p), "motion target round trip " + chain);
            Near(3.15f, p.MotionGain, "motion target maps to raw compatibility gain " + chain);
            FleshTuning.SetMotionTarget(p, 4f);
            Near(2f, FleshTuning.GetMotionTarget(p), "motion target upper clamp " + chain);
            Near(10f, p.MotionGain, "motion target expanded raw upper " + chain);
            FleshTuning.SetMotionTarget(p, -1f);
            Near(0f, FleshTuning.GetMotionTarget(p), "motion target lower clamp " + chain);
        }
    }

    private static void TestSoftnessRoundTripAndMonotonicity()
    {
        float[] points = { 0f, 0.25f, 0.5f, 0.75f, 1f, 1.25f, 1.5f, 2f };
        foreach (FleshPartId part in new[] { FleshPartId.Thigh, FleshPartId.Arm, FleshPartId.Belly })
        {
            foreach (bool chain in new[] { false, true })
            {
                float previousDamping = float.MaxValue;
                float previousElasticity = float.MaxValue;
                float previousStiffness = float.MaxValue;
                float previousInert = float.MinValue;
                float previousFrequency = float.MaxValue;
                foreach (float point in points)
                {
                    ThighParams p = ThighParams.CreatePartDefaults(part);
                    p.GamePhysics = chain;
                    float originalStrength = FleshTuning.GetStrength(p);
                    float originalMotion = p.MotionGain;
                    FleshTuning.SetSoftness(p, part, point);
                    Near(point, FleshTuning.GetSoftness(p, part),
                        part + " softness round trip chain=" + chain + " point=" + point);
                    Near(originalStrength, FleshTuning.GetStrength(p), "softness preserves strength");
                    Near(originalMotion, p.MotionGain, "softness preserves motion");

                    float damping = chain ? p.Chain.Damping : p.Thigh00.Damping;
                    float elasticity = chain ? p.Chain.Elasticity : p.Thigh00.Elasticity;
                    float stiffness = chain ? p.Chain.Stiffness : p.Thigh00.Stiffness;
                    float inert = chain ? p.Chain.Inert : p.Thigh00.Inert;
                    float frequency = chain ? p.Chain.JitterFreq : p.JitterFreq;
                    LessOrEqual(damping, previousDamping, "damping non-increasing");
                    LessOrEqual(elasticity, previousElasticity, "elasticity non-increasing");
                    LessOrEqual(stiffness, previousStiffness, "stiffness non-increasing");
                    GreaterOrEqual(inert, previousInert, "inert non-decreasing");
                    LessOrEqual(frequency, previousFrequency, "frequency non-increasing");
                    InRange(damping, 0f, 1f, "damping range");
                    InRange(elasticity, 0f, 1f, "elasticity range");
                    InRange(stiffness, 0f, 1f, "stiffness range");
                    InRange(inert, 0f, 1.5f, "inert range");
                    InRange(frequency, 0f, FleshParameterRanges.JitterFrequencyMax,
                        "frequency range");
                    previousDamping = damping;
                    previousElasticity = elasticity;
                    previousStiffness = stiffness;
                    previousInert = inert;
                    previousFrequency = frequency;
                }

                ThighParams enhanced = ThighParams.CreatePartDefaults(part);
                enhanced.GamePhysics = chain;
                FleshTuning.SetSoftness(enhanced, part, 2f);
                PluginData card = new PluginData();
                card.data["v"] = ThighParams.DataVersion;
                ThighParams.WritePart(card.data, "roundtrip_", enhanced);
                ThighParams reloaded = ThighParams.CreatePartDefaults(part);
                ThighParams.ReadPart(card.data, "roundtrip_", reloaded,
                    ThighParams.DataVersion);
                Near(2f, FleshTuning.GetSoftness(reloaded, part),
                    part + " enhanced softness survives card round trip chain=" + chain);
            }
        }
    }

    private static void TestThighBodySpace()
    {
        var p = new ChainParticle {
            ThighHistory = new UnityEngine.Vector3(-0.03f, 0, 0),
            PreviousOutput = new UnityEngine.Vector3(0.005f, 0, 0),
            Output = new UnityEngine.Vector3(0.04f, 0, 0)
        };
        var q = new UnityEngine.Quaternion { z = 0.70710678f, w = 0.70710678f };
        var gain = new UnityEngine.Vector3(1, 2, 1);
        var value = FleshChainSolver.InterpolateThigh(p, 0.5f, q, gain, 0.02f);
        Near(0f, value.x, "thigh rotation into body space");
        Near(0.0075f, value.y, "thigh directional gain and per-sample limits");
    }

    private static void TestFixedSamples()
    {
        double remainder = 0;
        var first = new FleshSimulationFrame(1f / 120f, ref remainder);
        Equal(0, first.Count, "first half frame retains input");
        Near(0.5f, first.Alpha, "high FPS interpolates output");
        var longFrame = new FleshSimulationFrame(1f / 20f, ref remainder);
        Equal(3, longFrame.Count, "20 FPS performs three physics steps");
        Near(1f / 6f, longFrame.Fraction(0), "first sample respects partial frame");
        Near(5f / 6f, longFrame.Fraction(2), "last sample respects partial frame");
        var next = new FleshSimulationFrame(1f / 120f, ref remainder);
        Equal(1, next.Count, "two half frames add up to a full tick");
        Near(0f, next.Alpha, "whole step leaves no remainder");
        int ticks = 0;
        for (int i = 0; i < 3000; i++)
            ticks += new FleshSimulationFrame(1f / 15f, ref remainder).Count;
        Equal(12000, ticks, "slow rendering loses no cumulative simulation time");
    }

    private static void TestEffectiveEditorValues()
    {
        foreach (FleshPartId part in new[] { FleshPartId.Breast, FleshPartId.Butt })
        {
            NativeBodyParams value = NativeBodyParams.CreateDefault(part);
            NativeBodyTuning.SetTargets(value, part, 1.3f, 0.9f, 0.7f);
            var expected = new NativeBoneValues[part == FleshPartId.Breast ? 3 : 2];
            for (int i = 0; i < expected.Length; i++)
                expected[i] = NativeBodyTuning.EffectiveBone(value, part, i);
            NativeBodyTuning.BeginOverride(value, part);
            True(value.AdvancedOverride, "per-bone editor takes ownership");
            for (int i = 0; i < expected.Length; i++)
            {
                NativeBoneValues current = NativeBodyTuning.EffectiveBone(value, part, i);
                Near(expected[i].Damping, current.Damping, "entering editor preserves damping");
                Near(expected[i].Elasticity, current.Elasticity, "entering editor preserves elasticity");
                Near(expected[i].Stiffness, current.Stiffness, "entering editor preserves stiffness");
                Near(expected[i].Inert, current.Inert, "entering editor preserves inertia");
                True(expected[i].Rotation == current.Rotation, "entering editor preserves rotation");
            }
            value.Bone1.Damping = 0.413f;
            NativeBodyTuning.BeginOverride(value, part);
            Near(0.413f, NativeBodyTuning.EffectiveBone(value, part, 1).Damping, "edits stay effective");
        }
        ThighParams preview = ThighParams.CreateDefault();
        foreach (bool chain in new[] { false, true })
        {
            ThighParams p = ThighParams.CreateDefault();
            p.GamePhysics = chain;
            FleshTuning.SetSoftness(p, FleshPartId.Thigh, 0.8f);
            True(FleshTuning.MatchesSoftnessCurve(p, FleshPartId.Thigh, preview), "mapped softness shown");
            if (chain) p.Chain.Elasticity = 0.93f;
            else p.Thigh00.Elasticity = 0.93f;
            True(!FleshTuning.MatchesSoftnessCurve(p, FleshPartId.Thigh, preview), "custom coefficients labelled");
        }
    }

    private static void TestIndependentObjects()
    {
        ThighParams first = FleshTuning.CreateFeelPreset(FleshPartId.Thigh, FleshFeelPreset.Natural);
        ThighParams second = FleshTuning.CreateFeelPreset(FleshPartId.Thigh, FleshFeelPreset.Natural);
        True(!ReferenceEquals(first, second), "preset instances are independent");
        True(!ReferenceEquals(first.Chain, second.Chain), "chain instances are independent");
        first.Chain.Weight = 0f;
        Near(1.06f, second.Chain.Weight, "preset mutation isolation");
    }

    private static void TestFeelPresets()
    {
        foreach (FleshPartId part in new[] { FleshPartId.Thigh, FleshPartId.Arm, FleshPartId.Belly })
        {
            float previous = 0f;
            foreach (FleshFeelPreset preset in Enum.GetValues(typeof(FleshFeelPreset)))
            {
                var p = FleshTuning.CreateFeelPreset(part, preset);
                True(FleshTuning.GetMotionTarget(p) > previous, part + " tier motion order");
                previous = FleshTuning.GetMotionTarget(p);
                foreach (bool chain in new[] { false, true })
                {
                    p.GamePhysics = chain;
                    True(FleshTuning.MatchesSoftnessCurve(p, part, ThighParams.CreateDefault()), part + " honest preset softness");
                    var amounts = chain ? p.ChainBones : p.Bones;
                    if (part == FleshPartId.Thigh)
                    {
                        True(amounts.Get(2).Amp > amounts.Get(3).Amp * 5, "thigh priority over calf");
                        True(amounts.Get(1).Amp <= 0.50f, "thigh structural limit");
                        True(amounts.Get(3).RotAmp <= 0.06f, "calf rotation restrained");
                    }
                }
                p.Enabled = false;
                p.ChainBones.Get(1).Enabled = false;
                p.ChainBones.Get(2).AxisX = 0.19f;
                FleshTuning.ApplyFeelPreset(p, part, preset);
                True(!p.Enabled && !p.ChainBones.Get(1).Enabled && p.GamePhysics, "presets preserve choices");
                Near(0.19f, p.ChainBones.Get(2).AxisX, "preset preserves axis");
            }
        }
        float lastBreast = 0f, lastButt = 0f;
        foreach (FleshFeelPreset preset in Enum.GetValues(typeof(FleshFeelPreset)))
        {
            var profile = new NativeBustProfile();
            profile.Tops[6].Enabled = false;
            profile.ApplyDanceLevel(preset);
            True(profile.Naked.MotionResponse > profile.Bra[0].MotionResponse &&
                profile.Bra[0].MotionResponse > profile.Tops[0].MotionResponse, "clothing-aware preset");
            True(!profile.Tops[6].Enabled && profile.Tops[6].Strength == profile.Tops[0].Strength, "all coordinate slots");
            var butt = NativeBodyTuning.CreateFeelPreset(FleshPartId.Butt, preset);
            True(profile.Tops[0].MotionResponse > lastBreast && butt.MotionResponse > lastButt, "native tier order");
            lastBreast = profile.Tops[0].MotionResponse;
            lastButt = butt.MotionResponse;
        }
    }

    private static void TestCardBoundsAndDeadKeys()
    {
        PluginData written = new PluginData();
        ThighParams.CreateDefault().WriteData(written);
        foreach (string suffix in new[] { "_rot", "_rad", "_lever", "_speed", "_sway", "_drive", "_spring", "_pdamp" })
        {
            True(!written.data.ContainsKey("t00" + suffix), "dead key omitted: " + suffix);
        }

        PluginData hostile = new PluginData();
        Dictionary<string, object> data = hostile.data;
        data["v"] = 56;
        data["gravity"] = 99f;
        data["weight"] = -4f;
        data["mg"] = 99f;
        data["jf"] = -2f;
        data["ms"] = 5f;
        data["c_w"] = 9f;
        data["c_g"] = -9f;
        data["c_d"] = 9f;
        data["c_e"] = -9f;
        data["c_s"] = 9f;
        data["c_i"] = -9f;
        data["c_jf"] = 9f;
        data["t00_damp"] = 9f;
        data["t00_elas"] = -9f;
        data["t00_stif"] = 9f;
        data["t00_inert"] = -9f;
        data["t00_rad"] = 123f; // legacy key must be ignored safely

        ThighParams p = ThighParams.CreateDefault();
        p.ReadData(hostile);
        Near(0.4f, p.Gravity, "card gravity clamp");
        Near(0f, p.Weight, "card weight clamp");
        Near(10f, p.MotionGain, "card motion clamp");
        Near(0f, p.JitterFreq, "card frequency clamp");
        Near(1f, p.MotionSmooth, "card smoothing clamp");
        Near(2f, p.Chain.Weight, "card chain weight clamp");
        Near(-0.4f, p.Chain.Gravity, "card chain gravity clamp");
        Near(1f, p.Chain.Damping, "card chain damping clamp");
        Near(0f, p.Chain.Elasticity, "card chain elasticity clamp");
        Near(1f, p.Chain.Stiffness, "card chain stiffness clamp");
        Near(0f, p.Chain.Inert, "card chain inert clamp");
        Near(5f, p.Chain.JitterFreq, "card chain frequency clamp");
        Near(1f, p.Thigh00.Damping, "card spring damping clamp");
        Near(0f, p.Thigh00.Elasticity, "card spring elasticity clamp");
        Near(1f, p.Thigh00.Stiffness, "card spring stiffness clamp");
        Near(0f, p.Thigh00.Inert, "card spring inert clamp");

        PluginData invalid = new PluginData();
        invalid.data["v"] = 56;
        invalid.data["enabled"] = "not-a-bool";
        invalid.data["gravity"] = float.NaN;
        invalid.data["weight"] = float.PositiveInfinity;
        invalid.data["mg"] = "not-a-number";
        invalid.data["jf"] = float.NegativeInfinity;
        invalid.data["ms"] = float.NaN;
        invalid.data["c_w"] = float.NaN;
        invalid.data["c_g"] = float.PositiveInfinity;
        invalid.data["c_d"] = "broken";
        invalid.data["c_e"] = float.NaN;
        invalid.data["c_s"] = float.PositiveInfinity;
        invalid.data["c_i"] = float.NegativeInfinity;
        invalid.data["c_jf"] = float.NaN;
        invalid.data["t00_damp"] = float.NaN;
        invalid.data["t00_elas"] = float.PositiveInfinity;
        invalid.data["t00_stif"] = "broken";
        invalid.data["t00_inert"] = float.NegativeInfinity;
        invalid.data["b0_amp"] = float.NaN;
        invalid.data["b0_ax"] = float.PositiveInfinity;
        invalid.data["b0_ay"] = "broken";
        invalid.data["b0_az"] = float.NegativeInfinity;
        invalid.data["b0_rot"] = float.NaN;
        invalid.data["cb0_amp"] = float.NaN;

        ThighParams safe = ThighParams.CreateDefault();
        safe.ReadData(invalid);
        True(safe.Enabled, "malformed card boolean preserves default");
        Near(0.05f, safe.Gravity, "NaN card gravity preserves default");
        Near(0.8f, safe.Weight, "infinite card weight preserves default");
        Near(1f, safe.MotionGain, "malformed card motion preserves default");
        Near(1f, safe.JitterFreq, "infinite card frequency preserves default");
        Near(0.25f, safe.MotionSmooth, "NaN card smoothing preserves default");
        Near(0.9f, safe.Chain.Weight, "NaN chain weight preserves default");
        Near(0.05f, safe.Chain.Gravity, "infinite chain gravity preserves default");
        Near(0.04f, safe.Chain.Damping, "malformed chain damping preserves default");
        Near(0.08f, safe.Chain.Elasticity, "NaN chain elasticity preserves default");
        Near(0.85f, safe.Chain.Stiffness, "infinite chain stiffness preserves default");
        Near(0.80f, safe.Chain.Inert, "infinite chain inert preserves default");
        Near(0.30f, safe.Chain.JitterFreq, "NaN chain frequency preserves default");
        Near(0.18f, safe.Thigh00.Damping, "NaN spring damping preserves default");
        Near(0.10f, safe.Thigh00.Elasticity, "infinite spring elasticity preserves default");
        Near(0.12f, safe.Thigh00.Stiffness, "malformed spring stiffness preserves default");
        Near(0.35f, safe.Thigh00.Inert, "infinite spring inert preserves default");
        Near(1f, safe.Bones.Get(0).Amp, "NaN bone amp preserves default");
        Near(1f, safe.Bones.Get(0).AxisX, "infinite bone axis preserves default");
        Near(1f, safe.Bones.Get(0).AxisY, "malformed bone axis preserves default");
        Near(1f, safe.Bones.Get(0).AxisZ, "negative infinite bone axis preserves default");
        Near(0.25f, safe.Bones.Get(0).RotAmp, "NaN bone rotation preserves default");
        Near(1f, safe.ChainBones.Get(0).Amp, "NaN chain bone amp preserves default");

        PluginData legacy = new PluginData();
        legacy.data["v"] = 50;
        legacy.data["weight"] = 0.1f;
        legacy.data["jf"] = 0.2f;
        legacy.data["ms"] = 0.4f;
        legacy.data["t00_damp"] = 0.99f;
        legacy.data["t00_elas"] = 0.99f;
        legacy.data["t00_stif"] = 0.99f;
        legacy.data["t00_inert"] = 0.99f;
        ThighParams migrated = ThighParams.CreateDefault();
        migrated.ReadData(legacy);
        Near(0.8f, migrated.Weight, "legacy spring weight migrates to current midpoint");
        Near(0.18f, migrated.Thigh00.Damping, "legacy spring damping migration");
        Near(0.10f, migrated.Thigh00.Elasticity, "legacy spring elasticity migration");
        Near(0.12f, migrated.Thigh00.Stiffness, "legacy spring stiffness migration");
        Near(0.35f, migrated.Thigh00.Inert, "legacy spring inert migration");
        Near(1f, migrated.JitterFreq, "legacy spring frequency migration");
        Near(0.25f, migrated.MotionSmooth, "legacy spring smoothing migration");
    }

    private static void TestFiniteValueBoundary()
    {
        Near(0.4f, FleshValue.Clamp(float.NaN, 0f, 1f, 0.4f), "NaN uses fallback");
        Near(0.4f, FleshValue.Clamp(float.PositiveInfinity, 0f, 1f, 0.4f),
            "positive infinity uses fallback");
        Near(0.4f, FleshValue.Clamp(float.NegativeInfinity, 0f, 1f, 0.4f),
            "negative infinity uses fallback");
        Near(1f, FleshValue.Clamp(4f, 0f, 1f, 0.4f), "finite upper clamp");
        Near(0f, FleshValue.Clamp(-4f, 0f, 1f, 0.4f), "finite lower clamp");
        Near(0.3f, FleshValue.ConvertClamped("not-a-number", 0f, 1f, 0.3f),
            "malformed conversion uses fallback");
        True(FleshValue.ConvertBoolean("broken", true), "malformed boolean uses fallback");
        Equal(56, FleshValue.ConvertInt32("broken", 56), "malformed integer uses fallback");

        ThighParams p = ThighParams.CreatePartDefaults(FleshPartId.Thigh);
        FleshTuning.SetStrength(p, float.NaN);
        Near(0.9f, FleshTuning.GetStrength(p), "NaN strength preserves current value");
        FleshTuning.SetSoftness(p, FleshPartId.Thigh, float.PositiveInfinity);
        Near(1f, FleshTuning.GetSoftness(p, FleshPartId.Thigh),
            "infinite softness preserves current value");
    }

    private static void TestSolverScalarMath()
    {
        Near(-1f, FleshSolverMath.NormalizeSignedAngle(359f),
            "angle-axis 359 degrees follows the -1 degree shortest path");
        Near(1f, FleshSolverMath.NormalizeSignedAngle(-359f),
            "angle-axis -359 degrees follows the +1 degree shortest path");
        Near(0f, FleshSolverMath.NormalizeSignedAngle(float.NaN),
            "non-finite angle-axis input is neutralized");
        var still = UnityEngine.Vector3.zero;
        var move = new UnityEngine.Vector3(0.1f, 0f, 0f);
        True(!FleshSolverMath.IsPoseCut(move * 0.79f, still, 1f / 60f, 0.08f), "ordinary motion stays live");
        True(FleshSolverMath.IsPoseCut(move, still, 1f / 60f, 0.08f), "instant root jump resets");
        True(FleshSolverMath.IsPoseCut(move, still, 1f / 15f, 0.08f), "a long frame still detects a jump from rest");
        True(!FleshSolverMath.IsPoseCut(move, move * 15f, 1f / 15f, 0.08f), "fast continuous low FPS motion stays live");
        True(FleshSolverMath.IsPoseCut(move * 10f, move * 150f, 1f / 15f, 0.08f), "large jumps always reset");
        True(FleshSolverMath.IsPoseCut(new UnityEngine.Vector3(float.NaN, 0f, 0f), still, 1f / 60f, 0.08f),
            "invalid root motion resets");
        UnityEngine.Vector3 bellyStable = new UnityEngine.Vector3(0.004f, -0.002f, 0.001f);
        UnityEngine.Vector3 bellyBase = FleshSolverMath.ClampBellyBase(bellyStable,
            bellyStable + new UnityEngine.Vector3(0f, 0.20f, 0f));
        Near(FleshSolverMath.BellyBaseDriftLimit,
            (bellyBase - bellyStable).magnitude,
            "belly base cannot accumulate beyond its stable-rest guard");
        UnityEngine.Vector3 bellyVisible = FleshSolverMath.ClampBellyLocal(bellyStable,
            bellyStable + new UnityEngine.Vector3(0.20f, 0f, 0f));
        Near(FleshSolverMath.BellyTotalOffsetLimit,
            (bellyVisible - bellyStable).magnitude,
            "belly final write cannot exceed the absolute noodle guard");
        UnityEngine.Vector3 bellyOrdinary = bellyStable +
            new UnityEngine.Vector3(0.006f, 0.002f, 0f);
        Near(0f, (FleshSolverMath.ClampBellyBase(bellyStable, bellyOrdinary) -
                  bellyOrdinary).magnitude,
            "ordinary belly rest movement is preserved below the guard");
        float highBellyWriteLimit = (0.02f + 0.01f * 1.30f) *
                                    FleshSolverMath.TargetRangeScale(1f, 0.78f);
        LessOrEqual(highBellyWriteLimit, FleshSolverMath.BellyTotalOffsetLimit,
            "belly noodle guard preserves the complete built-in high preset range");
        True(!FleshSolverMath.ShouldYieldConstraintRotation(false, false),
            "idle Timeline without constraints keeps Chain rotation");
        True(!FleshSolverMath.ShouldYieldConstraintRotation(true, false),
            "ordinary Timeline playback keeps Chain rotation");
        True(!FleshSolverMath.ShouldYieldConstraintRotation(false, true),
            "an idle character constraint keeps Chain rotation");
        True(FleshSolverMath.ShouldYieldConstraintRotation(true, true),
            "active Timeline character constraint yields Chain rotation only");
        True(!FleshSolverMath.ShouldUseTimelineSpringFallback(false, true, true),
            "disabled Timeline fallback keeps the selected Chain solver");
        True(!FleshSolverMath.ShouldUseTimelineSpringFallback(true, false, false),
            "spring mode needs no Timeline fallback while idle");
        True(!FleshSolverMath.ShouldUseTimelineSpringFallback(true, false, true),
            "selected spring mode remains spring during Timeline playback");
        True(!FleshSolverMath.ShouldUseTimelineSpringFallback(true, true, false),
            "selected Chain mode remains Chain while Timeline is idle");
        True(FleshSolverMath.ShouldUseTimelineSpringFallback(true, true, true),
            "selected Chain mode uses safe spring physics during Timeline playback");
        Near(1f, FleshSolverMath.DanceResponseScale(1f, 0.8f, 0.35f),
            "dance response reference is one");
        Near(2f, FleshSolverMath.DanceResponseScale(2f, 0.8f, 0.35f),
            "dance response gain is linear");
        Near(FleshSolverMath.DanceResponseScale(1f, 0.8f, 0.35f),
            FleshSolverMath.DanceResponseScale(float.NaN, 0.8f, 0.35f),
            "invalid dance gain uses safe reference");
        Near(0f, FleshSolverMath.ChainReturnResponse(0f),
            "zero chain frequency still disables return force");
        Near(0.4472136f, FleshSolverMath.ChainReturnResponse(0.20f),
            "low chain frequency keeps useful return response");
        Near(1f, FleshSolverMath.ChainReturnResponse(1f),
            "reference chain frequency keeps full return response");
        Near(1.4142136f, FleshSolverMath.ChainReturnResponse(2f),
            "enhanced chain frequency raises the return rate above reference");
        Near(1.35f, FleshSolverMath.TargetRangeScale(1f, 1f),
            "natural target keeps established visible range");
        Near(2f, FleshSolverMath.TargetRangeScale(2f, 2f),
            "enhanced target receives expanded safe visible range");
        float previousRange = 0f;
        for (int i = 0; i <= 20; i++)
        {
            float target = i / 10f;
            float range = FleshSolverMath.TargetRangeScale(0.8f, target);
            GreaterOrEqual(range, previousRange,
                "motion target monotonically expands safe visible range " + i);
            LessOrEqual(range, 2f, "target visible range stays inside safety cap " + i);
            previousRange = range;
        }

        ChainParams thigh = ThighParams.CreatePartDefaults(FleshPartId.Thigh).Chain;
        ChainParams belly = ThighParams.CreatePartDefaults(FleshPartId.Belly).Chain;
        Near(0.0794198f, FleshSolverMath.SingleParticleReturnStrength(thigh),
            "thigh scalar return reference");
        Near(0.2775f, FleshSolverMath.SingleParticleReturnStrength(belly),
            "belly scalar return reference");
        belly.JitterFreq = float.NaN;
        Near(0.2775f, FleshSolverMath.SingleParticleReturnStrength(belly),
            "invalid return frequency uses safe fallback");
        Near(0.5f, FleshSolverMath.AdjustPerFrameRate(0.5f, 1f / 60f),
            "frame rate adjustment preserves 60 FPS strength");
        Near(0.75f, FleshSolverMath.AdjustPerFrameRate(0.5f, 1f / 30f),
            "frame rate adjustment composes two reference steps");
        Near(0.2928932f, FleshSolverMath.AdjustPerFrameRate(0.5f, 1f / 120f),
            "frame rate adjustment splits a reference step");
        Near(0f, FleshSolverMath.AdjustPerFrameRate(float.NaN, 1f / 60f),
            "invalid reference strength uses safe zero");
        Near(1f, FleshSpringSolver.PartDriveScale(FleshPartId.Thigh),
            "thigh spring drive scale");
        Near(1f, FleshSpringSolver.PartDriveScale(FleshPartId.Arm),
            "arm spring drive scale");
        Near(4f, FleshSpringSolver.PartDriveScale(FleshPartId.Belly),
            "belly spring drive compensation");
        Near(0.65f, FleshSpringSolver.VelocityRetention(0.35f, 1f / 60f),
            "spring damping keeps its full range at 60 FPS");
        Near(0.4225f, FleshSpringSolver.VelocityRetention(0.35f, 1f / 30f),
            "spring damping composes at 30 FPS");
        Near(0.8062258f, FleshSpringSolver.VelocityRetention(0.35f, 1f / 120f),
            "spring damping composes at 120 FPS");
    }

    private static void TestChainFrameScalars()
    {
        ThighParams thigh = ThighParams.CreatePartDefaults(FleshPartId.Thigh);
        ThighParams belly = ThighParams.CreatePartDefaults(FleshPartId.Belly);

        Near(0.96f, FleshChainSolver.ComputeVelocityRetention(thigh.Chain, 1f / 60f),
            "chain damping retention at 60 FPS");
        Near(0.9216f, FleshChainSolver.ComputeVelocityRetention(thigh.Chain, 1f / 30f),
            "chain damping retention at 30 FPS");
        Near(0.4655642f, FleshChainSolver.ComputeSegmentAxialStrength(thigh.Chain, 1f / 60f),
            "chain axial strength at 60 FPS");
        Near(0.0438171f, FleshChainSolver.ComputeSegmentLateralStrength(thigh.Chain, 1f / 60f),
            "chain lateral strength at 60 FPS");
        Near(0.2775f, FleshChainSolver.ComputeSingleParticleReturnStrength(
            belly.Chain, 1f / 60f), "single-particle return at 60 FPS");

        ChainParticle scalarPath = new ChainParticle
        {
            Position = new UnityEngine.Vector3(0.01f, 0.02f, 0f),
            PrevPosition = new UnityEngine.Vector3(0f, 0.02f, 0f),
            PreviousDt = 1f / 60f,
            RestLength = 0.1f,
        };
        ChainParticle wrapperPath = new ChainParticle
        {
            Position = scalarPath.Position,
            PrevPosition = scalarPath.PrevPosition,
            PreviousDt = scalarPath.PreviousDt,
            RestLength = scalarPath.RestLength,
        };
        UnityEngine.Vector3 anchor = UnityEngine.Vector3.zero;
        UnityEngine.Vector3 move = new UnityEngine.Vector3(0.001f, 0f, 0f);
        UnityEngine.Vector3 angular = new UnityEngine.Vector3(0f, 2f, 0f);
        UnityEngine.Vector3 gravity = new UnityEngine.Vector3(0f, -0.01f, 0f);
        float retention = FleshChainSolver.ComputeVelocityRetention(thigh.Chain, 1f / 60f);
        FleshChainSolver.Integrate(scalarPath, anchor, move, angular, gravity,
            thigh.Chain.Weight, 0.5f, 1f / 60f, retention);
        FleshChainSolver.Integrate(wrapperPath, anchor, move, angular, gravity,
            thigh.Chain.Weight, 0.5f, thigh.Chain, 1f / 60f);
        Near(wrapperPath.Position.x, scalarPath.Position.x,
            "cached chain integration preserves x output");
        Near(wrapperPath.Position.y, scalarPath.Position.y,
            "cached chain integration preserves y output");
        Near(wrapperPath.Position.z, scalarPath.Position.z,
            "cached chain integration preserves z output");
    }

    private static void Near(float expected, float actual, string message)
    {
        _assertions++;
        if (Math.Abs(expected - actual) > Epsilon)
        {
            throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual);
        }
    }

    private static void Equal(int expected, int actual, string message)
    {
        _assertions++;
        if (expected != actual)
        {
            throw new InvalidOperationException(message + ": expected " + expected + ", got " + actual);
        }
    }

    private static void True(bool value, string message)
    {
        _assertions++;
        if (!value)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void LessOrEqual(float value, float limit, string message)
    {
        _assertions++;
        if (value > limit + Epsilon)
        {
            throw new InvalidOperationException(message + ": " + value + " > " + limit);
        }
    }

    private static void GreaterOrEqual(float value, float limit, string message)
    {
        _assertions++;
        if (value + Epsilon < limit)
        {
            throw new InvalidOperationException(message + ": " + value + " < " + limit);
        }
    }

    private static void InRange(float value, float min, float max, string message)
    {
        _assertions++;
        if (value < min - Epsilon || value > max + Epsilon)
        {
            throw new InvalidOperationException(message + ": " + value + " outside " + min + ".." + max);
        }
    }
}
