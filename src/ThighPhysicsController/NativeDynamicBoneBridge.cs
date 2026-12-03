using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ThighPhysicsController;

/// <summary>
/// Owns the game's native breast/butt DynamicBone_Ver02 chains. This is the
/// small, compatibility-oriented subset previously supplied by BPC.
/// </summary>
internal sealed class NativeDynamicBoneBridge
{
    private static readonly FieldInfo ParticlesField = typeof(DynamicBone_Ver02)
        .GetField("Particles", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly ChaControl _control;
    private readonly Dictionary<int, TargetSnapshot> _original =
        new Dictionary<int, TargetSnapshot>();
    private readonly Dictionary<int, int> _loggedMode = new Dictionary<int, int>();

    internal NativeDynamicBoneBridge(ChaControl control)
    {
        _control = control;
    }

    internal void Apply(FleshPartId part, NativeBodyParams value)
    {
        if (_control == null || value == null)
            return;
        int firstKind = part == FleshPartId.Breast ? 0 : 2;
        ApplyTarget(_control.getDynamicBoneBust((ChaInfo.DynamicBoneKind)firstKind), part, value,
            firstKind);
        ApplyTarget(_control.getDynamicBoneBust((ChaInfo.DynamicBoneKind)(firstKind + 1)), part,
            value, firstKind + 1);
        // Match BPC's commit order: write both breast tables first, then capture
        // the currently displayed shape as the DynamicBone baseline once.
        if (part == FleshPartId.Breast)
            _control.ReSetupDynamicBoneBust(0);
    }

    internal void RestoreAll()
    {
        foreach (TargetSnapshot snapshot in _original.Values)
            snapshot.Restore();
        _original.Clear();
        if (_control != null)
            _control.ReSetupDynamicBoneBust(0);
    }

    private void ApplyTarget(DynamicBone_Ver02 target, FleshPartId part, NativeBodyParams value,
        int kind)
    {
        if (target == null)
            return;
        int id = target.GetInstanceID();
        if (!_original.ContainsKey(id))
            _original[id] = new TargetSnapshot(target, ParticlesField);
        if (!value.Enabled)
        {
            _original[id].Restore();
            LogMode(id, part, kind, "Original", 0, value);
            return;
        }

        if (!target.enabled)
            target.enabled = true;

        NativeMotionFrame motionFrame;
        if (!MotionFrames.TryGetValue(target, out motionFrame))
            MotionFrames.Add(target, motionFrame = new NativeMotionFrame());
        motionFrame.MotionDrive = NativeBodyTuning.MotionDrive(value.MotionResponse);
        if (!FleshValue.IsFinite(target.UpdateRate) || target.UpdateRate <= 0f) target.UpdateRate = 60f;
        // DynamicBone discards the outstanding fraction when it hits its loop cap.
        // Allow one spare step for a partial tick carried in from the previous frame.
        int catchUpSteps = (int)Math.Ceiling(Math.Min(24d, target.UpdateRate * FleshSimulationFrame.MaxSteps / 60d)) + 1;
        target.HeavyLoopMaxCount = Math.Max(target.HeavyLoopMaxCount, catchUpSteps);
        target.setGravity(0, new Vector3(0f,
            FleshValue.Clamp(value.Gravity, -FleshParameterRanges.NativeGravityMax,
                FleshParameterRanges.NativeGravityMax, 0f), 0f), true);
        int matched = part == FleshPartId.Breast
            ? ApplyBreast(target, value)
            : ApplyButt(target, value);
        LogMode(id, part, kind, "NativeChain", matched, value);
    }

    private void LogMode(int id, FleshPartId part, int kind, string mode, int matched,
        NativeBodyParams value)
    {
        int modeKey = mode == "NativeChain" ? 1 : 0;
        int previous;
        if (_loggedMode.TryGetValue(id, out previous) && previous == modeKey)
            return;
        _loggedMode[id] = modeKey;
        UnityEngine.Debug.Log("FPC_NATIVE_APPLY part=" + part + " kind=" + kind +
            " mode=" + mode + " matched=" + matched +
            " strength=" + value.Strength.ToString("F3") +
            " softness=" + value.Softness.ToString("F3") +
            " motion_target=" + value.MotionResponse.ToString("F3"));
    }

    private static int ApplyBreast(DynamicBone_Ver02 target, NativeBodyParams value)
    {
        if (target.Patterns == null || target.Patterns.Count == 0)
            return 0;
        DynamicBone_Ver02.BonePtn pattern = target.Patterns[0];
        int matched = 0;
        for (int i = 0; i < pattern.Params.Count; i++)
        {
            DynamicBone_Ver02.BoneParameter parameter = pattern.Params[i];
            NativeBoneValues spec;
            if (!TryGetSpec(FleshPartId.Breast, parameter.Name, value, out spec))
                continue;
            parameter.IsRotationCalc = spec.Rotation;
            parameter.Damping = spec.Damping;
            parameter.Elasticity = spec.Elasticity;
            parameter.Stiffness = spec.Stiffness;
            parameter.Inert = spec.Inert;
            matched++;
        }
        // Match BPC exactly: copy the edited table to ParticlePtn and select it.
        // Apply() performs the baseline refresh after both sides are committed.
        for (int i = 0; i < pattern.Params.Count && i < pattern.ParticlePtns.Count; i++)
            CopyToParticlePattern(pattern.Params[i], pattern.ParticlePtns[i]);
        target.setPtn(0, true);
        return matched;
    }

    private static int ApplyButt(DynamicBone_Ver02 target, NativeBodyParams value)
    {
        var particles = ParticlesField == null
            ? null
            : ParticlesField.GetValue(target) as List<DynamicBone_Ver02.Particle>;
        if (particles == null)
            return 0;
        int matched = 0;
        for (int i = 0; i < particles.Count; i++)
        {
            DynamicBone_Ver02.Particle particle = particles[i];
            if (particle == null || particle.refTrans == null)
                continue;
            NativeBoneValues spec;
            if (!TryGetSpec(FleshPartId.Butt, particle.refTrans.name, value, out spec))
                continue;
            particle.IsRotationCalc = spec.Rotation;
            particle.Damping = spec.Damping;
            particle.Elasticity = spec.Elasticity;
            particle.Stiffness = spec.Stiffness;
            particle.Inert = spec.Inert;
            matched++;
        }
        return matched;
    }

    private static bool TryGetSpec(FleshPartId part, string name, NativeBodyParams value, out NativeBoneValues spec)
    {
        string key = NativeBodyTuning.NormalizeBoneName(name);
        int index = -1;
        if (part == FleshPartId.Breast)
        {
            if (key == "cf_j_bust01_L") index = 0;
            else if (key == "cf_j_bust02_L") index = 1;
            else if (key == "cf_j_bust03_L") index = 2;
        }
        else
        {
            if (key == "cf_d_siri01_L") index = 0;
            else if (key == "cf_j_siri_L_01") index = 1;
        }
        spec = index < 0 ? default(NativeBoneValues) : NativeBodyTuning.EffectiveBone(value, part, index);
        return index >= 0;
    }

    private static void CopyToParticlePattern(DynamicBone_Ver02.BoneParameter source,
        DynamicBone_Ver02.ParticlePtn target)
    {
        target.IsRotationCalc = source.IsRotationCalc;
        target.Damping = source.Damping;
        target.Elasticity = source.Elasticity;
        target.Stiffness = source.Stiffness;
        target.Inert = source.Inert;
    }

    private static readonly Dictionary<DynamicBone_Ver02, NativeMotionFrame> MotionFrames =
        new Dictionary<DynamicBone_Ver02, NativeMotionFrame>();

    // Native collisions, shape limits and transform writes stay in DynamicBone.
    // It normally applies the whole root delta to the first tick and zeroes it for
    // all catch-up ticks. Express each tick's particle history relative to the
    // final pose so native constraints see the intermediate pose's relative motion.
    [HarmonyPatch(typeof(DynamicBone_Ver02), "UpdateDynamicBones")]
    private static class SampleNativeFrame
    {
        private static void Prefix(DynamicBone_Ver02 __instance, float __0,
            float ___UpdateTime, Vector3 ___ObjectPrevPosition)
        {
            NativeMotionFrame frame;
            if (MotionFrames.TryGetValue(__instance, out frame))
                frame.Begin(__instance, __0, ___UpdateTime, ___ObjectPrevPosition);
        }
    }

    [HarmonyPatch(typeof(DynamicBone_Ver02), "UpdateParticles1")]
    private static class SampleNativeStep
    {
        private static void Prefix(DynamicBone_Ver02 __instance,
            List<DynamicBone_Ver02.Particle> ___Particles, ref Vector3 ___ObjectMove)
        {
            Apply(__instance, ___Particles, ref ___ObjectMove);
        }

        internal static void Apply(DynamicBone_Ver02 __instance, List<DynamicBone_Ver02.Particle> ___Particles,
            ref Vector3 ___ObjectMove)
        {
            NativeMotionFrame frame;
            if (MotionFrames.TryGetValue(__instance, out frame) && frame.Remaining > 0)
                frame.Step(___Particles, ref ___ObjectMove);
        }
    }

    [HarmonyPatch(typeof(DynamicBone_Ver02), "SkipUpdateParticles")]
    private static class SampleSkippedNativeStep
    {
        private static void Prefix(DynamicBone_Ver02 __instance,
            List<DynamicBone_Ver02.Particle> ___Particles, ref Vector3 ___ObjectMove)
        {
            SampleNativeStep.Apply(__instance, ___Particles, ref ___ObjectMove);
        }
    }

    private sealed class TargetSnapshot
    {
        private readonly DynamicBone_Ver02 _target;
        private readonly bool _enabled;
        private readonly int _loopLimit;
        private readonly float _updateRate;
        private readonly Vector3 _gravity;
        private readonly List<BoneState> _parameters = new List<BoneState>();
        private readonly List<ParticleState> _particles = new List<ParticleState>();

        public TargetSnapshot(DynamicBone_Ver02 target, FieldInfo particlesField)
        {
            _target = target;
            _enabled = target.enabled;
            _loopLimit = target.HeavyLoopMaxCount;
            _updateRate = target.UpdateRate;
            _gravity = target.Gravity;
            if (target.Patterns != null && target.Patterns.Count > 0)
            {
                foreach (DynamicBone_Ver02.BoneParameter parameter in target.Patterns[0].Params)
                    _parameters.Add(new BoneState(parameter));
            }
            var particles = particlesField == null ? null :
                particlesField.GetValue(target) as List<DynamicBone_Ver02.Particle>;
            if (particles != null)
            {
                foreach (DynamicBone_Ver02.Particle particle in particles)
                    _particles.Add(new ParticleState(particle));
            }
        }

        public void Restore()
        {
            MotionFrames.Remove(_target);
            if (_target == null)
                return;
            _target.HeavyLoopMaxCount = _loopLimit;
            _target.UpdateRate = _updateRate;
            _target.setGravity(0, _gravity, true);
            if (_target.Patterns != null && _target.Patterns.Count > 0)
            {
                foreach (DynamicBone_Ver02.BoneParameter parameter in _target.Patterns[0].Params)
                {
                    BoneState state = _parameters.Find(x => x.Name == parameter.Name);
                    if (state != null)
                        state.Apply(parameter);
                }
                _target.setPtn(0, true);
            }
            var particles = ParticlesField == null ? null :
                ParticlesField.GetValue(_target) as List<DynamicBone_Ver02.Particle>;
            if (particles != null)
            {
                foreach (DynamicBone_Ver02.Particle particle in particles)
                {
                    string name = particle == null || particle.refTrans == null
                        ? string.Empty : particle.refTrans.name;
                    ParticleState state = _particles.Find(x => x.Name == name);
                    if (state != null)
                        state.Apply(particle);
                }
            }
            _target.enabled = _enabled;
        }
    }

    private sealed class BoneState
    {
        public readonly string Name;
        private readonly bool _rotation;
        private readonly float _damping;
        private readonly float _elasticity;
        private readonly float _stiffness;
        private readonly float _inert;

        public BoneState(DynamicBone_Ver02.BoneParameter value)
        {
            Name = value.Name;
            _rotation = value.IsRotationCalc;
            _damping = value.Damping;
            _elasticity = value.Elasticity;
            _stiffness = value.Stiffness;
            _inert = value.Inert;
        }

        public void Apply(DynamicBone_Ver02.BoneParameter value)
        {
            value.IsRotationCalc = _rotation;
            value.Damping = _damping;
            value.Elasticity = _elasticity;
            value.Stiffness = _stiffness;
            value.Inert = _inert;
        }
    }

    private sealed class ParticleState
    {
        public readonly string Name;
        private readonly bool _rotation;
        private readonly float _damping;
        private readonly float _elasticity;
        private readonly float _stiffness;
        private readonly float _inert;

        public ParticleState(DynamicBone_Ver02.Particle value)
        {
            Name = value == null || value.refTrans == null ? string.Empty : value.refTrans.name;
            _rotation = value != null && value.IsRotationCalc;
            _damping = value == null ? 0f : value.Damping;
            _elasticity = value == null ? 0f : value.Elasticity;
            _stiffness = value == null ? 0f : value.Stiffness;
            _inert = value == null ? 0f : value.Inert;
        }

        public void Apply(DynamicBone_Ver02.Particle value)
        {
            if (value == null)
                return;
            value.IsRotationCalc = _rotation;
            value.Damping = _damping;
            value.Elasticity = _elasticity;
            value.Stiffness = _stiffness;
            value.Inert = _inert;
        }
    }
}
