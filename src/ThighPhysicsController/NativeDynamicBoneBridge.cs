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
    // One owner per native slot. A disabled slot must not keep a stale snapshot
    // or rewrite settings later made by another bone editor.
    private readonly TargetSnapshot[] _original = new TargetSnapshot[4];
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
        bool changed = ApplyTarget(_control.getDynamicBoneBust((ChaInfo.DynamicBoneKind)firstKind), part, value,
            firstKind);
        changed |= ApplyTarget(_control.getDynamicBoneBust((ChaInfo.DynamicBoneKind)(firstKind + 1)), part,
            value, firstKind + 1);
        // Match BPC's commit order: write both breast tables first, then capture
        // the currently displayed shape as the DynamicBone baseline once.
        if (changed && part == FleshPartId.Breast)
            _control.ReSetupDynamicBoneBust(0);
    }

    internal void RestoreAll()
    {
        bool refresh = false;
        for (int kind = 0; kind < _original.Length; ++kind)
        {
            var snapshot = _original[kind];
            if (snapshot == null) continue;
            _original[kind] = null;
            snapshot.Restore();
            if (kind < 2 && snapshot.Target != null && _control != null &&
                snapshot.Target == _control.getDynamicBoneBust((ChaInfo.DynamicBoneKind)kind))
                refresh = true;
        }
        if (refresh) _control.ReSetupDynamicBoneBust(0);
    }

    private bool ApplyTarget(DynamicBone_Ver02 target, FleshPartId part, NativeBodyParams value,
        int kind)
    {
        var prior = _original[kind];
        if (prior != null && (!value.Enabled || target == null || prior.Target != target))
        {
            _original[kind] = null;
            prior.Restore();
            if (!value.Enabled && target != null && prior.Target == target)
            {
                LogMode(target.GetInstanceID(), part, kind, "Original", 0, value);
                return true;
            }
        }
        if (!value.Enabled || target == null) return false;
        int id = target.GetInstanceID();
        if (_original[kind] == null)
            _original[kind] = new TargetSnapshot(target, ParticlesField, part == FleshPartId.Breast);

        if (!target.enabled)
            target.enabled = true;

        NativeMotionFrame motionFrame;
        if (!MotionFrames.TryGetValue(target, out motionFrame))
            MotionFrames.Add(target, motionFrame = new NativeMotionFrame());
        motionFrame.BindProfile(value);
        motionFrame.MotionDrive = part == FleshPartId.Breast && !value.AdvancedOverride
            ? NativeBodyTuning.BustMotionDrive(value.MotionResponse)
            : NativeBodyTuning.MotionDrive(value.MotionResponse);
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
        return true;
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

    // Preserve the MMD pose scheduler. Its optional smooth solver must yield
    // to the normal game loop for exactly the chains that Soma owns.
    internal static bool InstallNativePriority(Harmony harmony)
    {
        foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type solver = a.GetType("MmdDynamicBoneStabilizer.HighFpsSmoothSolver", false);
            Type plugin = a.GetType("MmdDynamicBoneStabilizer.Plugin", false);
            if (solver == null || plugin == null) continue;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            MethodInfo solve = solver.GetMethod("OnVer02UpdateDynamicBones", flags,
                null, new[] { typeof(DynamicBone_Ver02), typeof(float) }, null);
            if (solve == null || solve.ReturnType != typeof(bool)) continue;
            harmony.Patch(solve, prefix: new HarmonyMethod(typeof(NativeDynamicBoneBridge),
                nameof(YieldBodySolver)));
            MethodInfo skip = plugin.GetMethod("ShouldRestoreSkippedFrameCompensation", flags,
                null, new[] { typeof(Component) }, null);
            if (skip != null && skip.ReturnType == typeof(bool))
                harmony.Patch(skip, prefix: new HarmonyMethod(typeof(NativeDynamicBoneBridge),
                    nameof(YieldBodySkip)));
            return true;
        }
        return false;
    }

    private static bool YieldBodySolver(DynamicBone_Ver02 __0, ref bool __result)
    {
        if (ReferenceEquals(__0, null) || !MotionFrames.ContainsKey(__0)) return true;
        __result = true; // allow DynamicBone_Ver02.UpdateDynamicBones
        return false;
    }

    private static bool YieldBodySkip(Component __0, ref bool __result)
    {
        var body = __0 as DynamicBone_Ver02;
        if (ReferenceEquals(body, null) || !MotionFrames.ContainsKey(body)) return true;
        __result = false; // allow Soma's SkipUpdateParticles prefix to run
        return false;
    }

    [HarmonyPatch(typeof(DynamicBone_Ver02), "UpdateParticles2")]
    private static class CaptureNativePose
    {
        private static void Postfix(DynamicBone_Ver02 __instance, List<DynamicBone_Ver02.Particle> ___Particles)
        {
            NativeMotionFrame frame;
            if (MotionFrames.TryGetValue(__instance, out frame)) frame.Capture(___Particles);
        }
    }

    [HarmonyPatch(typeof(DynamicBone_Ver02), "ApplyParticlesToTransforms")]
    private static class DisplayNativePose
    {
        private static void Prefix(DynamicBone_Ver02 __instance, List<DynamicBone_Ver02.Particle> ___Particles,
            float ___UpdateTime, out NativeMotionFrame __state)
        {
            if (MotionFrames.TryGetValue(__instance, out __state))
                __state.Present(___Particles, ___UpdateTime * __instance.UpdateRate);
        }

        private static void Finalizer(NativeMotionFrame __state)
        {
            if (__state != null) __state.RestoreSimulation();
        }
    }

    [HarmonyPatch(typeof(DynamicBone_Ver02), "ResetParticlesPosition")]
    private static class ClearNativePose
    {
        private static void Postfix(DynamicBone_Ver02 __instance)
        {
            NativeMotionFrame frame;
            if (MotionFrames.TryGetValue(__instance, out frame)) frame.ClearPose();
        }
    }

    // Native collisions, shape limits and transform writes stay in DynamicBone.
    // It normally applies the whole root delta to the first tick and zeroes it for
    // all catch-up ticks. Express each tick's particle history relative to the
    // final pose so native constraints see the intermediate pose's relative motion.
    [HarmonyPatch(typeof(DynamicBone_Ver02), "UpdateDynamicBones")]
    private static class SampleNativeFrame
    {
        [HarmonyPriority(Priority.First)]
        [HarmonyBefore("codex.koikatu.mmddynamicbonestabilizer")]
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
            NativeMotionFrame frame;
            if (MotionFrames.TryGetValue(__instance, out frame) && frame.Remaining > 0)
                frame.Step(___Particles, ref ___ObjectMove);
        }
    }

    [HarmonyPatch(typeof(DynamicBone_Ver02), "SkipUpdateParticles")]
    private static class SampleSkippedNativeStep
    {
        // Own partial steps too. Other plugins may completely suppress the
        // game's skip routine, losing half the root motion at 120 Hz.
        [HarmonyPriority(Priority.First + 100)]
        private static bool Prefix(DynamicBone_Ver02 __instance,
            List<DynamicBone_Ver02.Particle> ___Particles, ref Vector3 ___ObjectMove)
        {
            NativeMotionFrame frame;
            if (!MotionFrames.TryGetValue(__instance, out frame) ||
                ___Particles == null || ___Particles.Count < 2 ||
                ___Particles[0] == null || ___Particles[0].Transform == null) return true;
            return !frame.CarryBetweenTicks(___Particles, ___ObjectMove, ___Particles[0].Transform.position);
        }
    }

    private sealed class TargetSnapshot
    {
        private readonly DynamicBone_Ver02 _target;
        internal DynamicBone_Ver02 Target => _target;
        private readonly bool _enabled;
        private readonly int _pattern;
        private readonly Vector3 _patternGravity;
        private readonly DynamicBone_Ver02.BonePtn _first;
        private readonly List<BoneState> _patternStates = new List<BoneState>();
        private readonly int _loopLimit;
        private readonly float _updateRate;
        private readonly Vector3 _gravity;
        private readonly List<BoneState> _parameters = new List<BoneState>();
        private readonly List<ParticleState> _particles = new List<ParticleState>();

        public TargetSnapshot(DynamicBone_Ver02 target, FieldInfo particlesField, bool breast)
        {
            _target = target;
            _enabled = target.enabled;
            _loopLimit = target.HeavyLoopMaxCount;
            _updateRate = target.UpdateRate;
            _gravity = target.Gravity;
            _pattern = target.PtnNo;
            if (target.Patterns != null && target.Patterns.Count > 0)
            {
                _first = target.Patterns[0];
                _patternGravity = _first.Gravity;
                if (breast)
                {
                    foreach (var parameter in _first.Params)
                        _parameters.Add(new BoneState(parameter));
                    foreach (var state in _first.ParticlePtns)
                        _patternStates.Add(new BoneState(state));
                }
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
            if (_first != null && _target.Patterns != null && _target.Patterns.Count > 0 &&
                ReferenceEquals(_target.Patterns[0], _first))
            {
                _target.setGravity(0, _patternGravity, false);
                foreach (var parameter in _first.Params)
                {
                    BoneState state = _parameters.Find(x => x.Name == parameter.Name);
                    if (state != null) state.Apply(parameter);
                }
                // ResetPosition reads ParticlePtns, not Params. The two tables
                // can legitimately differ, so restore them independently.
                for (int i = 0; i < _patternStates.Count && i < _first.ParticlePtns.Count; ++i)
                    _patternStates[i].Apply(_first.ParticlePtns[i]);
                if (_patternStates.Count != 0 && _pattern >= 0 && _pattern < _target.Patterns.Count)
                    _target.setPtn(_pattern, true);
            }
            _target.Gravity = _gravity;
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
            // Soma only ever turns a target on. Do not undo an external disable.
            if (!_enabled && _target.enabled) _target.enabled = false;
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

        public BoneState(DynamicBone_Ver02.ParticlePtn value)
        {
            _rotation = value.IsRotationCalc;
            _damping = value.Damping;
            _elasticity = value.Elasticity;
            _stiffness = value.Stiffness;
            _inert = value.Inert;
        }

        public void Apply(DynamicBone_Ver02.ParticlePtn value)
        {
            value.IsRotationCalc = _rotation;
            value.Damping = _damping;
            value.Elasticity = _elasticity;
            value.Stiffness = _stiffness;
            value.Inert = _inert;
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
