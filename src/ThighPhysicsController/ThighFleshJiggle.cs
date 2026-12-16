using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using static ThighPhysicsController.FleshSafetyGuard;

namespace ThighPhysicsController;

/// <summary>
/// Drives the configured soft-tissue bones for one body region.
/// Two modes:
/// - Spring mode (default): acceleration + angular velocity driven offsets in character local space.
/// - Chain mode ("Game DynamicBone chain physics"): a port of the game's DynamicBone_Ver02
///   chain-particle algorithm (root particle follows the anchor bone, child particles use
///   spring + length constraints, anchor movement drives the chain).
/// </summary>
#if SOMA_KK
[DefaultExecutionOrder(31999)]
#else
[DefaultExecutionOrder(30000)]
#endif
public sealed partial class ThighFleshJiggle : MonoBehaviour
{
    public FleshPartId PartId { get; private set; }

    public ChaControl ChaControlRef;
    public ThighParams ParamsRef;

    private readonly List<FleshBone> _bones = new List<FleshBone>();
    private readonly List<SideChain> _chains = new List<SideChain>();

    private bool _chainsBuilt;
    private double _stepRemainder;
    private float _time;
    private float _springLogTime;
    private float _chainTime;
    private float _chainLogTime;
    private bool _constraintSafeRotationsLastFrame;
    private bool _metricsEnabledLastFrame;
    private bool _collectMetricsThisFrame;
    private bool _runtimeStatusLogged;
    private float _retryTimer;
    private int _boneRetryAttempts;
    private const int MaxBoneRetryAttempts = 3;
    private FleshBoneLookup _boneLookup;
    private int _externalChainCount;
    private bool _chainPoseSettleActive;
    private int _chainPoseSettleMinFrames;
    private int _chainPoseSettleTimeoutFrames;
    private int _chainPoseStableFrames;
    private int _chainPoseSettleElapsedFrames;
    private bool _shapeRebasePending;
    private bool _lastGamePhysics;
    private bool _timelineSpringFallbackLastFrame;
    private FleshPartId _partId = FleshPartId.Thigh;
    private int _distalIndex = 3;

    // Timeline and Studio can write flesh-bone rotations in small increments.  A
    // five-degree ownership threshold lets those writes slip under Soma's radar and
    // makes Chain RC aim from a stale scene-load base.  Soma's own previous write is
    // deterministic in local space, so a sub-degree tolerance is enough to separate
    // float noise from a real external pose write.
    private const float ExternalRotationThreshold = 0.35f;
    public void Initialize(ChaControl control, ThighParams param, FleshPartId partId)
    {
        PartId = partId;
        _partId = partId;
        FleshPartDef def = FleshPartDef.Get(partId);
        _distalIndex = 0;
        for (int c = 0; c < def.Chains.Length; c++)
        {
            for (int b = 0; b < def.Chains[c].BoneIndexes.Length; b++)
            {
                if (def.Chains[c].BoneIndexes[b] > _distalIndex)
                {
                    _distalIndex = def.Chains[c].BoneIndexes[b];
                }
            }
        }
        ChaControlRef = control;
        ParamsRef = param;
        _retryTimer = 0f;
        _boneRetryAttempts = 0;
        RebuildSkeleton();
    }

    private void RebuildSkeleton()
    {
        ReleaseLegLayer();
        FleshPartDef def = FleshPartDef.Get(_partId);
        _runtimeStatusLogged = false;
        _lastGamePhysics = ParamsRef != null && ParamsRef.GamePhysics;
        _boneLookup = ChaControlRef == null ? null : new FleshBoneLookup(ChaControlRef);
        _externalChainCount = 0;
        _bones.Clear();
        for (int c = 0; c < def.Chains.Length; c++)
        {
            AddChainBones(def.Chains[c], c);
        }
        BuildChains();
        ThighPhysicsControllerPlugin.LogRuntime("SOMA_RUNTIME_INIT part=" + def.DisplayName +
            " bones=" + _bones.Count +
            " enabled=" + (ParamsRef != null && ParamsRef.Enabled) +
            " solver=" + (ParamsRef != null && ParamsRef.GamePhysics ? "Chain" : "Spring") +
            " external_chains=" + _externalChainCount +
            " discovery_retry=" + _boneRetryAttempts +
            " collectMetrics=" + ThighPhysicsControllerPlugin.DebugCollectMetrics.Value);
    }

    private void AddChainBones(FleshChainDef chainDef, int chainIndex)
    {
        if (chainDef.Paired)
        {
            AddChainSide(chainDef, "L", chainIndex);
            AddChainSide(chainDef, "R", chainIndex);
        }
        else
        {
            AddChainSide(chainDef, "", chainIndex);
        }
    }

    private void AddChainSide(FleshChainDef chainDef, string side, int chainIndex)
    {
        if (_boneLookup != null && _boneLookup.ShouldYield(chainDef, side))
        {
            _externalChainCount++;
            return;
        }
        List<FleshBone> sideBones = new List<FleshBone>();
        for (int i = 0; i < chainDef.BoneNameTemplates.Length; i++)
        {
            string boneName = chainDef.BoneNameTemplates[i].Replace("{side}", side);
            sideBones.Add(AddBone(boneName, chainDef.BoneIndexes[i]));
        }
        for (int i = 0; i + 1 < sideBones.Count; i++)
        {
            FleshBone current = sideBones[i];
            FleshBone next = sideBones[i + 1];
            if (current != null && next != null && next.Bone != null)
            {
                current.AimChild = next.Bone;
                current.Next = next;
                current.RestDirLocal = current.Bone.InverseTransformDirection(
                    next.Bone.position - current.Bone.position);
            }
        }
    }

    private void BuildChains()
    {
        _stepRemainder = 0d;
        _chains.Clear();
        FleshPartDef def = FleshPartDef.Get(_partId);
        for (int c = 0; c < def.Chains.Length; c++)
        {
            FleshChainDef chainDef = def.Chains[c];
            if (chainDef.Paired)
            {
                BuildChain(chainDef, "L", c);
                BuildChain(chainDef, "R", c);
            }
            else
            {
                BuildChain(chainDef, "", c);
            }
        }
        _chainsBuilt = true;
    }

    private void BuildChain(FleshChainDef chainDef, string side, int chainIndex)
    {
        if (_boneLookup != null && _boneLookup.ShouldYield(chainDef, side))
            return;
        Transform anchor = FindBone(chainDef.AnchorTemplate.Replace("{side}", side));
        if (anchor == null)
        {
            return;
        }
        SideChain chain = new SideChain();
        chain.Anchor = anchor;
        if (_partId == FleshPartId.Thigh)
            chain.Leg = new FleshLegPose(anchor, FindBone("cf_j_leg01_" + side), FindBone("cf_j_leg03_" + side));
        chain.SimAnchorPos = chain.PrevAnchorPos = anchor.position;
        chain.SimAnchorRot = chain.PrevAnchorRot = anchor.rotation;
        for (int i = 0; i < chainDef.BoneNameTemplates.Length; i++)
        {
            Transform bone = FindBone(chainDef.BoneNameTemplates[i].Replace("{side}", side));
            if (bone == null)
            {
                continue;
            }
            ChainParticle particle = new ChainParticle();
            particle.Bone = bone;
            if (chain.Leg != null)
            {
                for (int n = 0; n < _bones.Count; n++)
                    if (_bones[n].Bone == bone)
                    {
                        particle.LegBone = _bones[n];
                        _bones[n].Leg = chain.Leg;
                        break;
                    }
            }
            particle.ParentBone = bone.parent;
            particle.BoneIndex = chainDef.BoneIndexes[i];
            FleshStateReset.Chain(particle);
            particle.BaseLocal = bone.localPosition;
            particle.SafeBaseLocal = bone.localPosition;
            particle.BaseRotLocal = bone.localRotation;
            particle.LastAppliedRotLocal = Quaternion.identity;
            chain.Particles.Add(particle);
        }
        if (chain.Particles.Count >= 1)
        {
            _chains.Add(chain);
        }
    }

    // Give the clean animation locals back before the next animation / IK pass.
    // Explicit events and manual ticks can happen between Updates, so release is
    // idempotent and also runs on every ownership boundary.
    private void Update()
    {
        if (Time.deltaTime > 0f) ReleaseLegLayer();
    }
    private void OnDisable() => ReleaseLegLayer();

    private void ReleaseLegLayer()
    {
        if (_partId != FleshPartId.Thigh) return;
        for (int i = 0; i < _bones.Count; i++)
            _bones[i].LegLayer.Release(_bones[i].Bone);
    }

    internal bool ReleaseForBaseline(Transform target)
    {
        if (_partId != FleshPartId.Thigh) return false;
        for (int i = 0; i < _bones.Count; i++)
        {
            var item = _bones[i];
            if (!ReferenceEquals(item.Bone, target)) continue;
            item.LegLayer.Release(item.Bone);
            return true;
        }
        return false;
    }

    private void ReanchorLeg()
    {
        ReleaseLegLayer();
        _stepRemainder = 0d;
        for (int i = 0; i < _chains.Count; i++) ReanchorWholeChain(_chains[i]);
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone b = _bones[i];
            if (!b.Bone) continue;
            b.AnimatedRotLocal = b.LastSetRotLocal = b.Bone.localRotation;
            FleshStateReset.Spring(b, b.Bone.localPosition);
        }
    }

    public void ResetState()
    {
        ReleaseLegLayer();
        ResetMetricWindow();
        ResetPerformanceWindow();
        _metricWarmupRemaining = 2f;
        if (_bones.Count == 0 && ChaControlRef != null && ParamsRef != null)
        {
            // Explicit reset/reload is a new discovery opportunity even after an
            // unsupported skeleton exhausted its bounded background retries.
            _boneRetryAttempts = 0;
            _retryTimer = 0f;
            RebuildSkeleton();
        }
        else
        {
            BuildChains();
        }
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone bone = _bones[i];
            if (!bone.Bone) continue;
            if (_partId == FleshPartId.Thigh)
                bone.AnimatedRotLocal = bone.LastSetRotLocal = bone.Bone.localRotation;
            // Note: PristineLocal/PristineRot are intentionally NOT re-captured here.
            // They are the card-default pose recorded when the bone was first added, so
            // Clear shape keeps working after switching chain/spring modes.
            FleshStateReset.Spring(bone, bone.Bone.localPosition);
        }
    }

    public void ClearDeformation()
    {
        if (_partId == FleshPartId.Thigh)
        {
            // The live base can be an authored local from the current FK pose.
            // The initial card pose is only a last resort for corrupt transforms.
            ReanchorLeg();
            return;
        }
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone bone = _bones[i];
            if (bone.Bone == null)
            {
                continue;
            }
            bone.Bone.localPosition = bone.PristineLocal;
            bone.Bone.localRotation = bone.PristineRot;
            bone.AnimatedRotLocal = bone.PristineRot;
            bone.LastSetRotLocal = bone.PristineRot;
            FleshStateReset.Spring(bone, bone.PristineLocal);
        }
        // Rebuild chains AFTER restoring the pristine pose, otherwise the chain
        // particles keep the pre-restore (deformed) positions and pull bones back
        // to the deformation, making repeated Clear shape presses worse.
        BuildChains();
    }

    public void RestorePoseAndResetState()
    {
        ClearDeformation();
        ResetMetricWindow();
        ResetPerformanceWindow();
        _metricWarmupRemaining = 2f;
    }

    /// <summary>
    /// Prepare for a Studio/Timeline pose transition without restoring the card's
    /// pristine pose. Chain mode first removes only the deformation owned by Soma,
    /// then yields for a few LateUpdate frames so Timeline can establish the loaded
    /// pose before the chain's rest geometry is captured again.
    /// </summary>
    public void PrepareForExternalPoseChange(int settleFrames)
    {
        if (ParamsRef == null || (!ParamsRef.GamePhysics && _partId != FleshPartId.Thigh))
        {
            // Non-leg Spring mode already has its own drift/re-anchor path. Preserve its
            // established transition behaviour.
            RestorePoseAndResetState();
            return;
        }

        RemoveOwnedChainDeformation();
        if (_partId != FleshPartId.Thigh) _shapeRebasePending = false;
        _chainPoseSettleActive = true;
        _chainPoseSettleMinFrames = Math.Max(2, settleFrames);
        _chainPoseSettleTimeoutFrames = Math.Max(12, settleFrames + 8);
        _chainPoseStableFrames = 0;
        _chainPoseSettleElapsedFrames = 0;
        CapturePoseSample();
        ResetMetricWindow();
        ResetPerformanceWindow();
        _metricWarmupRemaining = 2f;
    }

    /// <summary>
    /// PushUp and maker body sliders queue ShapeBody work that ChaControl applies
    /// later in the frame. Remove Soma's current output, yield until that body pose
    /// is stable, then make it the new pristine/rest pose. Spring must participate
    /// too, otherwise arm and belly interpret a breast-shape refresh as motion.
    /// </summary>
    public void PrepareForExternalShapeChange(int settleFrames)
    {
        if (ParamsRef == null)
            return;

        if (ParamsRef.GamePhysics)
            RemoveOwnedChainDeformation();
        else
            RemoveOwnedSpringDeformation();

        _shapeRebasePending = true;
        _chainPoseSettleActive = true;
        _chainPoseSettleMinFrames = Math.Max(2, settleFrames);
        _chainPoseSettleTimeoutFrames = Math.Max(12, settleFrames + 8);
        _chainPoseStableFrames = 0;
        _chainPoseSettleElapsedFrames = 0;
        CapturePoseSample();
        ResetMetricWindow();
        ResetPerformanceWindow();
        _metricWarmupRemaining = 2f;
    }

    private void BeginChainModeCapture(int settleFrames)
    {
        // A mutable ThighParams instance can switch modes without ApplyFlesh seeing a
        // newly enabled component. Do not reuse particles from the last time Chain was
        // active; sample the current Spring/Timeline pose and rebuild from it.
        _chainPoseSettleActive = true;
        _shapeRebasePending = false;
        _chainPoseSettleMinFrames = Math.Max(2, settleFrames);
        _chainPoseSettleTimeoutFrames = Math.Max(12, settleFrames + 8);
        _chainPoseStableFrames = 0;
        _chainPoseSettleElapsedFrames = 0;
        CapturePoseSample();
        ResetMetricWindow();
        ResetPerformanceWindow();
        _metricWarmupRemaining = 2f;
    }

    private void RemoveOwnedChainDeformation()
    {
        if (_partId == FleshPartId.Thigh) { ReanchorLeg(); return; }
        if (!_chainsBuilt || _chains.Count == 0)
        {
            BuildChains();
        }
        for (int i = 0; i < _chains.Count; i++)
        {
            SideChain chain = _chains[i];
            for (int j = 0; j < chain.Particles.Count; j++)
            {
                ChainParticle particle = chain.Particles[j];
                if (particle == null || particle.Bone == null)
                {
                    continue;
                }

                Vector3 expectedLocal = particle.BaseLocal + particle.LastAppliedLocal;
                if ((particle.Bone.localPosition - expectedLocal).sqrMagnitude < 0.000001f)
                {
                    particle.Bone.localPosition = particle.BaseLocal;
                }
                else
                {
                    // Another owner already wrote a pose. Keep it instead of forcing
                    // the older chain base over Timeline's current value.
                    particle.BaseLocal = particle.Bone.localPosition;
                }

                Quaternion expectedRot = particle.BaseRotLocal * particle.LastAppliedRotLocal;
                if (Quaternion.Angle(particle.Bone.localRotation, expectedRot) < 0.5f)
                {
                    particle.Bone.localRotation = particle.BaseRotLocal;
                }
                else
                {
                    particle.BaseRotLocal = particle.Bone.localRotation;
                }
                FleshStateReset.ReanchorChain(particle);
            }
            if (chain.Anchor != null)
            {
                chain.PrevAnchorPos = chain.Anchor.position;
                chain.PrevAnchorRot = chain.Anchor.rotation;
            }
            ResetChainInputHistory(chain);
        }
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone bone = _bones[i];
            if (bone != null && bone.Bone != null)
            {
                FleshStateReset.Spring(bone, bone.Bone.localPosition);
            }
        }
    }

    private void RemoveOwnedSpringDeformation()
    {
        if (_partId == FleshPartId.Thigh) { ReanchorLeg(); return; }
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone flesh = _bones[i];
            if (flesh == null || flesh.Bone == null)
                continue;

            Vector3 expectedLocal = flesh.BaseLocal + flesh.LastAppliedLocal;
            if ((flesh.Bone.localPosition - expectedLocal).sqrMagnitude < 0.000001f)
                flesh.Bone.localPosition = flesh.BaseLocal;
            else
                flesh.BaseLocal = flesh.Bone.localPosition;

            if (Quaternion.Angle(flesh.Bone.localRotation, flesh.LastSetRotLocal) < 0.5f)
                flesh.Bone.localRotation = flesh.AnimatedRotLocal;
            else
                flesh.AnimatedRotLocal = flesh.Bone.localRotation;

            flesh.LastSetRotLocal = flesh.Bone.localRotation;
            FleshStateReset.Spring(flesh, flesh.Bone.localPosition);
        }
    }

    private void CapturePoseSample()
    {
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone bone = _bones[i];
            if (bone == null || bone.Bone == null)
            {
                continue;
            }
            bone.PoseSampleLocal = bone.Bone.localPosition;
            bone.PoseSampleRot = bone.Bone.localRotation;
        }
    }

    private bool UpdateExternalPoseSettle()
    {
        if (!_chainPoseSettleActive)
        {
            return false;
        }
        if (ParamsRef == null)
        {
            _chainPoseSettleActive = false;
            _shapeRebasePending = false;
            return false;
        }

        bool stable = true;
        if (_partId == FleshPartId.Thigh)
            for (int i = 0; i < _chains.Count; i++)
                if (_chains[i].Leg.Moving) stable = false;
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone bone = _bones[i];
            if (bone == null || bone.Bone == null)
            {
                continue;
            }
            if ((bone.Bone.localPosition - bone.PoseSampleLocal).sqrMagnitude > 0.00000025f ||
                Quaternion.Angle(bone.Bone.localRotation, bone.PoseSampleRot) > 0.35f)
            {
                stable = false;
            }
            bone.PoseSampleLocal = bone.Bone.localPosition;
            bone.PoseSampleRot = bone.Bone.localRotation;
        }

        _chainPoseStableFrames = stable ? _chainPoseStableFrames + 1 : 0;
        _chainPoseSettleElapsedFrames++;
        _chainPoseSettleMinFrames--;
        _chainPoseSettleTimeoutFrames--;
        if ((_chainPoseSettleMinFrames <= 0 && _chainPoseStableFrames >= 2) ||
            _chainPoseSettleTimeoutFrames <= 0)
        {
            if (_shapeRebasePending && (_partId != FleshPartId.Thigh || _chainPoseStableFrames >= 2))
            {
                // A body-shape edit is a legitimate new rest pose, not drift.
                for (int i = 0; i < _bones.Count; i++)
                {
                    FleshBone bone = _bones[i];
                    if (bone == null || bone.Bone == null)
                        continue;
                    bone.PristineLocal = bone.Bone.localPosition;
                    bone.PristineRot = bone.Bone.localRotation;
                    bone.PristineScale = bone.Bone.localScale;
                    bone.AnimatedRotLocal = bone.PristineRot;
                    bone.LastSetRotLocal = bone.PristineRot;
                }
            }
            // Build after Timeline's LateUpdate-visible pose has settled. The solver
            // intentionally starts next frame so this capture cannot create a spike.
            if (_partId == FleshPartId.Thigh) ReanchorLeg();
            else BuildChains();
            for (int i = 0; i < _bones.Count && _partId != FleshPartId.Thigh; i++)
            {
                FleshBone bone = _bones[i];
                if (bone != null && bone.Bone != null)
                {
                    FleshStateReset.Spring(bone, bone.Bone.localPosition);
                }
            }
            _chainPoseSettleActive = false;
            bool shapeRebase = _shapeRebasePending;
            _shapeRebasePending = false;
            UnityEngine.Debug.Log("SOMA_POSE_REBASE part=" + _partId +
                " frames=" + _chainPoseSettleElapsedFrames +
                " reason=" + (shapeRebase ? "body_shape_" : "") +
                (_chainPoseStableFrames >= 2 ? "stable" : "timeout"));
        }
        return true;
    }

    private void ResetFleshBoneState(FleshBone flesh)
    {
        if (flesh == null || flesh.Bone == null)
        {
            return;
        }
        _metricSafetyResets++;
        bool badBone = IsNan(flesh.Bone.localPosition) || IsBadQuat(flesh.Bone.localRotation);
        if (badBone)
        {
            flesh.Bone.localPosition = IsNan(flesh.PristineLocal) ? Vector3.zero : flesh.PristineLocal;
            flesh.Bone.localRotation = IsBadQuat(flesh.PristineRot) ? Quaternion.identity : flesh.PristineRot;
        }
        if (IsNan(flesh.Bone.localScale) || flesh.Bone.localScale.sqrMagnitude < 1e-8f)
        {
            Vector3 pristineScale = IsNan(flesh.PristineScale) ? Vector3.one : flesh.PristineScale;
            flesh.Bone.localScale = pristineScale.sqrMagnitude < 1e-8f ? Vector3.one : pristineScale;
        }
        FleshStateReset.Spring(flesh, flesh.Bone.localPosition);
    }

    private void ResetChainParticle(ChainParticle particle)
    {
        if (particle == null || particle.Bone == null)
        {
            return;
        }
        _metricSafetyResets++;
        if (IsNan(particle.BaseLocal))
        {
            particle.BaseLocal = Vector3.zero;
        }
        if (IsBadQuat(particle.BaseRotLocal))
        {
            particle.BaseRotLocal = Quaternion.identity;
        }
        if (IsNan(particle.Bone.localPosition) || IsBadQuat(particle.Bone.localRotation))
        {
            particle.Bone.localPosition = particle.BaseLocal;
            particle.Bone.localRotation = particle.BaseRotLocal;
        }
        if (IsNan(particle.Bone.localScale) || particle.Bone.localScale.sqrMagnitude < 1e-8f)
        {
            particle.Bone.localScale = Vector3.one;
        }
        FleshStateReset.Chain(particle);
    }

    private FleshBone AddBone(string name, int boneIndex)
    {
        Transform bone = FindBone(name);
        if (bone == null)
        {
            return null;
        }
        FleshBone flesh = new FleshBone();
        flesh.Bone = bone;
        flesh.Parent = bone.parent;
        flesh.PristineLocal = bone.localPosition;
        flesh.PristineRot = bone.localRotation;
        flesh.AnimatedRotLocal = bone.localRotation;
        flesh.LastSetRotLocal = bone.localRotation;
        flesh.PristineScale = bone.localScale;
        flesh.BaseLocal = bone.localPosition;
        FleshStateReset.Spring(flesh, bone.localPosition);
        flesh.BoneIndex = boneIndex;
        flesh.PrevParentRot = bone.parent == null ? Quaternion.identity : bone.parent.rotation;
        _bones.Add(flesh);
        return flesh;
    }

    private Transform FindBone(string name)
    {
        return _boneLookup == null ? null : _boneLookup.Find(name);
    }

    private void CheckBones()
    {
        if (_bones.Count == 0)
        {
            if (_boneRetryAttempts >= MaxBoneRetryAttempts)
                return;
            if (ChaControlRef != null && ParamsRef != null)
            {
                _retryTimer += Time.deltaTime;
                if (_retryTimer >= 0.5f)
                {
                    _retryTimer = 0f;
                    _boneRetryAttempts++;
                    RebuildSkeleton();
                }
            }
            return;
        }
        bool missing = false;
        for (int i = 0; i < _bones.Count; i++)
        {
            if (_bones[i].Bone == null || !_bones[i].Bone.gameObject.activeInHierarchy)
            {
                missing = true;
                break;
            }
        }
        if (missing && ChaControlRef != null && ParamsRef != null)
        {
            if (_boneRetryAttempts >= MaxBoneRetryAttempts)
                return;
            _retryTimer += Time.deltaTime;
            if (_retryTimer >= 0.5f)
            {
                _retryTimer = 0f;
                _boneRetryAttempts++;
                RebuildSkeleton();
            }
        }
        else if (!missing)
        {
            _retryTimer = 0f;
            _boneRetryAttempts = 0;
        }
    }

    private void LateUpdate()
    {
        StudioOrder.Prepare();
        if (Time.deltaTime > 0f) ReleaseLegLayer();
        CheckBones();
        if (!_runtimeStatusLogged && ParamsRef != null)
        {
            _runtimeStatusLogged = true;
            ThighPhysicsControllerPlugin.LogRuntime("SOMA_RUNTIME_STATUS part=" + PartId +
                " bones=" + _bones.Count +
                " enabled=" + ParamsRef.Enabled +
                " solver=" + (ParamsRef.GamePhysics ? "Chain" : "Spring") +
                " collectMetrics=" + ThighPhysicsControllerPlugin.DebugCollectMetrics.Value);
        }
        if (_bones.Count == 0 || ParamsRef == null)
        {
            return;
        }
        if (!ParamsRef.Enabled)
        {
            // Restore the pose when the part is turned off; otherwise the last
            // deformation stays frozen on the bones and Clear shape cannot fix it.
            ClearDeformation();
            return;
        }
        bool collectMetrics = ThighPhysicsControllerPlugin.DebugCollectMetrics.Value;
        _collectMetricsThisFrame = collectMetrics;
        if (!collectMetrics && _metricsEnabledLastFrame)
        {
            ResetMetricWindow();
            ResetPerformanceWindow();
        }
        _metricsEnabledLastFrame = collectMetrics;
        if (_partId == FleshPartId.Thigh)
        {
            for (int i = 0; i < _chains.Count; i++)
            {
                var leg = _chains[i].Leg;
                leg.Sample();
                if (!ThighPhysicsControllerPlugin.AutoResetPoseOnStudioChange.Value)
                    leg.Discontinuous = false;
            }
        }
        bool timelineSpringFallback = FleshSolverMath.ShouldUseTimelineSpringFallback(
            ThighPhysicsControllerPlugin.TimelinePlaybackSpringFallback.Value,
            ParamsRef.GamePhysics, StudioOrder.Timeline(ChaControlRef, TimelineConstraintBridge.IsTimelinePlaying()));
        if (timelineSpringFallback && ThighPhysicsControllerPlugin.TimelineSpringFallbackAuto.Value)
        {
            // Auto mode: apply the fallback only to characters actually driven by
            // Timeline (NodesConstraints). The bridge caches this per character/frame.
            Transform characterRoot = ChaControlRef == null ? null : ChaControlRef.transform;
            timelineSpringFallback = TimelineConstraintBridge.ShouldYieldChainRotations(characterRoot);
        }
        if (timelineSpringFallback != _timelineSpringFallbackLastFrame)
        {
            _timelineSpringFallbackLastFrame = timelineSpringFallback;
            if (timelineSpringFallback)
            {
                // Timeline authors can drive limbs through GuideObject, IK, NodesConstraints
                // or custom interpolables. Their transforms are not reliably descendants
                // of ChaControl, so do not run the hierarchy-sensitive Chain solver while
                // Timeline owns the pose. Spring is independent and remains physically live.
                RemoveOwnedChainDeformation();
                _chainPoseSettleActive = false;
                _shapeRebasePending = false;
                ResetState();
            }
            else if (ParamsRef.GamePhysics)
            {
                BeginChainModeCapture(2);
            }
            UnityEngine.Debug.Log("SOMA_TIMELINE_SAFE part=" + PartId +
                " action=" + (timelineSpringFallback
                    ? "chain_to_spring"
                    : "spring_to_chain"));
        }
        if (UpdateExternalPoseSettle())
        {
            return;
        }
        if (ParamsRef.GamePhysics != _lastGamePhysics)
        {
            _lastGamePhysics = ParamsRef.GamePhysics;
            if (_lastGamePhysics)
            {
                BeginChainModeCapture(2);
                if (_partId == FleshPartId.Thigh) return;
            }
            else
            {
                _chainPoseSettleActive = false;
                _shapeRebasePending = false;
                RemoveOwnedChainDeformation();
                ResetState();
            }
        }
        float dt = Time.deltaTime;
        if (!FleshValue.IsFinite(dt) || dt <= 0f)
            return;
        bool chainMode = ParamsRef.GamePhysics && !timelineSpringFallback;
        if (dt > FleshSimulationFrame.MaxDuration)
        {
            // A stall has no intermediate animation samples. Start clean at the
            // current pose instead of replaying a teleport or carrying time debt.
            if (chainMode) RemoveOwnedChainDeformation();
            else RemoveOwnedSpringDeformation();
            _stepRemainder = 0d;
            return;
        }
        var frame = new FleshSimulationFrame(dt, ref _stepRemainder);
        if (chainMode)
        {
            long allocatedBefore = collectMetrics ? ReadAllocatedBytes() : -1L;
            long started = collectMetrics ? Stopwatch.GetTimestamp() : 0L;
            UpdateChainPhysics(frame, dt);
            if (collectMetrics)
            {
                RecordSolverDuration(started, allocatedBefore, "Chain");
                FlushMetrics(dt, "Chain");
            }
            return;
        }
        long springAllocatedBefore = collectMetrics ? ReadAllocatedBytes() : -1L;
        long springStarted = collectMetrics ? Stopwatch.GetTimestamp() : 0L;
        UpdateSpringPhysics(frame, dt);
        if (collectMetrics)
        {
            string springMode = timelineSpringFallback ? "Spring(TimelineSafe)" : "Spring";
            RecordSolverDuration(springStarted, springAllocatedBefore, springMode);
            FlushMetrics(dt, springMode);
        }
    }

    private void UpdateSpringPhysics(FleshSimulationFrame frame, float dt)
    {
        Transform character = ChaControlRef == null ? null : ChaControlRef.transform;
        if (character == null) return;
        _time += dt;
        ThighBoneParams shared = ParamsRef.Thigh00;
        float weight = ParamsRef.Weight;
        float frequency = ParamsRef.JitterFreq;
        float retention = FleshSpringSolver.VelocityRetention(shared.Damping, FleshSimulationFrame.Step);
        // Preserve the reference response and bound retained energy at enhanced frequencies.
        retention *= Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(frequency));
        float stiffness = Mathf.Clamp01(shared.Stiffness);
        float springRate = Mathf.Lerp(Mathf.Clamp01(shared.Elasticity), 1f, stiffness * 0.12f);
        float restore = 1f - (float)Math.Pow(1f - springRate, 0.05f + 0.95f * frequency);
        bool thigh = _partId == FleshPartId.Thigh;
        if (thigh)
        {
            retention = 0.96f * (1f - Mathf.Clamp01(shared.Damping));
            restore = FleshSpringSolver.ThighReturn(shared.Elasticity, stiffness, frequency);
        }
        bool belly = _partId == FleshPartId.Belly;
        float bellyGain = belly ? FleshSolverMath.BellyDrive(ParamsRef.MotionGain) : 1f;
        if (belly) retention *= 0.78f;
        float driveScale = FleshSolverMath.DanceResponseScale(belly ? 1f : ParamsRef.MotionGain, 0.8f, shared.Inert)
            * FleshSpringSolver.PartDriveScale(_partId);
        float outputScale = weight / 0.8f;
        Quaternion toBody = Quaternion.Inverse(character.rotation);
        Vector3 gravity = toBody * new Vector3(0f, -ParamsRef.Gravity * 0.009f, 0f);

        // Restore only our last write before sampling any child's animated base.
        // This also makes an offset crossing zero return exactly to its base.
        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone flesh = _bones[i];
            flesh.PhysicsActive = false;
            Transform bone = flesh.Bone;
            if (bone == null) { _bones.Clear(); _retryTimer = 0f; return; }
            if (bone.parent == null) continue;
            if (IsNan(bone.localPosition) || IsBadQuat(bone.localRotation))
            {
                ResetFleshBoneState(flesh);
                continue;
            }
            if (flesh.Parent != bone.parent)
            {
                flesh.Parent = bone.parent;
                flesh.AnimatedRotLocal = flesh.LastSetRotLocal = bone.localRotation;
                FleshStateReset.Spring(flesh, bone.localPosition);
            }
            Vector3 observed = bone.localPosition;
            if (thigh || (observed - (flesh.BaseLocal + flesh.LastAppliedLocal)).sqrMagnitude > 1e-10f)
            {
                if ((observed - flesh.BaseLocal).sqrMagnitude > 0.005f * 0.005f)
                {
                    _metricReanchors++;
                    flesh.LastReanchorTime = _time;
                    FleshStateReset.Spring(flesh, observed);
                }
                flesh.BaseLocal = observed;
            }
            if (thigh || Quaternion.Angle(bone.localRotation, flesh.LastSetRotLocal) > ExternalRotationThreshold)
                flesh.AnimatedRotLocal = bone.localRotation;
            // For legs the last output has already been removed. An observed
            // difference is authored motion, not drift towards the card pose.
            if (!thigh && ThighPhysicsControllerPlugin.AutoFixSpringDrift.Value &&
                (flesh.BaseLocal - flesh.PristineLocal).sqrMagnitude > 0.005f * 0.005f &&
                _time - flesh.LastReanchorTime > 1f)
            {
                flesh.DriftWatchTime += dt;
                if (flesh.DriftWatchTime > 2f)
                    flesh.BaseLocal = Vector3.MoveTowards(flesh.BaseLocal, flesh.PristineLocal, 0.03f * dt);
            }
            else flesh.DriftWatchTime = 0f;
            bone.localPosition = flesh.BaseLocal;
            bone.localRotation = flesh.LastSetRotLocal = flesh.AnimatedRotLocal;
            flesh.LastAppliedLocal = Vector3.zero;
            flesh.PhysicsActive = true;
        }

        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone flesh = _bones[i];
            if (!flesh.PhysicsActive) continue;
            float amp = ParamsRef.Bones.GetAmp(flesh.BoneIndex);
            Vector3 baseWorld = flesh.Bone.position;
            Vector3 baseMove = baseWorld - flesh.FrameBase;
            Vector3 velocity = baseMove / dt;
            if ((flesh.Leg != null && flesh.Leg.Discontinuous) || amp <= 0f || IsNan(baseWorld) || IsNan(flesh.Offset) || IsNan(flesh.AccelSmoothed) ||
                FleshSolverMath.IsPoseCut(baseMove, flesh.ObservedVelocity, dt, 0.15f))
            {
                if (amp > 0f) _metricReanchors++;
                FleshStateReset.Spring(flesh, flesh.BaseLocal);
                if (amp > 0f && !IsNan(velocity)) flesh.ObservedVelocity = velocity;
                continue;
            }
            flesh.ObservedVelocity = velocity;
            Quaternion rotation = flesh.Parent.rotation;
            Vector3 angular = toBody * AngularDelta(flesh.PrevParentRot, rotation)
                * (FleshSimulationFrame.Step / dt);
            // Adjacent frame velocities are measured at the centres of their
            // intervals. Using dt squared here invents acceleration on alternating frames.
            Vector3 acceleration = toBody * ((velocity - flesh.FrameVelocity) *
                (2f / (dt + flesh.PreviousDt)));
            acceleration.x *= 1.25f;
            acceleration.z *= 1.25f;
            Vector3 firstAcceleration = thigh
                ? frame.FirstTickInput(acceleration, ref flesh.PendingAcceleration) : acceleration;
            Vector3 lever = toBody * (baseWorld - flesh.Parent.position);
            float limit = (thigh ? 0.022f : 0.009f) * (0.4f + weight) * amp * (1f - shared.Stiffness * 0.4f);
            for (int tick = 0; tick < frame.Count; tick++)
            {
                Vector3 sample = Vector3.Lerp(flesh.FrameBase, baseWorld, frame.Fraction(tick));
                Vector3 move = toBody * (sample - flesh.PrevBaseWorld);
                flesh.PrevBaseWorld = sample;
                move.x *= 1.25f;
                move.z *= 1.25f;
                flesh.AccelSmoothed = Vector3.Lerp(flesh.AccelSmoothed, tick == 0 ? firstAcceleration : acceleration, ParamsRef.MotionSmooth);
                Vector3 angularChange = angular - flesh.AngularVelBody;
                flesh.AngularVelBody = Vector3.Lerp(flesh.AngularVelBody, angular, ParamsRef.MotionSmooth);
                flesh.RenderPreviousOffset = flesh.FilteredOffset;
                if (thigh)
                {
                    Vector3 impulse = -Vector3.ClampMagnitude(flesh.AccelSmoothed, 40f)
                        * (FleshSimulationFrame.Step * FleshSimulationFrame.Step * driveScale);
                    flesh.Offset = FleshSpringSolver.StepThigh(flesh.Offset, ref flesh.PrevOffset,
                        impulse, retention, restore, 0.05f);
                }
                else
                {
                    Vector3 drive = (Vector3.ClampMagnitude(flesh.AccelSmoothed, 40f) * 0.00025f -
                        Vector3.Cross(angularChange, lever) * 0.035f) * driveScale;
                    Vector3 carry = move * (shared.Inert * driveScale);
                    Vector3 speed = (flesh.Offset - flesh.PrevOffset) * retention;
                    flesh.PrevOffset = flesh.Offset + carry;
                    flesh.Offset = Vector3.ClampMagnitude((flesh.Offset + speed + carry + drive) * (1f - restore), 0.03f);
                }
                flesh.FilteredOffset = belly ? FleshSolverMath.FilterBellyOutput(
                    ref flesh.FilterInput, flesh.FilteredOffset, flesh.Offset) : flesh.Offset;
                flesh.PreviousTilt = flesh.RotSmoothed;
                Vector3 tilt = new Vector3(flesh.AccelSmoothed.z, 0f, flesh.AccelSmoothed.x) * driveScale;
                flesh.RotSmoothed = Vector3.Lerp(flesh.RotSmoothed, tilt * bellyGain, belly ? 0.16f : 0.25f);
            }
            flesh.PrevParentRot = rotation;
            flesh.PreviousDt = dt;
            flesh.FrameVelocity = velocity;
            flesh.FrameBase = baseWorld;
            Vector3 sag = gravity / Mathf.Max(shared.Elasticity, 0.005f);
            Vector3 offset = Vector3.Lerp(flesh.RenderPreviousOffset, flesh.FilteredOffset, frame.Alpha) * bellyGain + sag;
            Vector3 axes = ParamsRef.Bones.GetAxis(flesh.BoneIndex);
            offset = Vector3.Scale(offset, axes) * (amp * outputScale);
            flesh.LastApplied = belly ? FleshSolverMath.LimitBellyMotion(offset, limit) : Vector3.ClampMagnitude(offset, limit);
            if (belly)
            {
                Vector3 rest = Vector3.Scale(sag, axes) * (amp * outputScale);
                flesh.BellyRestWorld = character.TransformDirection(FleshSolverMath.LimitBellyMotion(rest, limit));
            }
        }

        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone flesh = _bones[i];
            if (!flesh.PhysicsActive) continue;
            Vector3 travel = character.TransformDirection(flesh.LastApplied);
            if (flesh.Leg != null) travel = flesh.Leg.Protect(travel, flesh.BoneIndex);
            Vector3 world = flesh.Parent.TransformPoint(flesh.BaseLocal) + travel;
            flesh.Bone.localPosition = flesh.Parent.InverseTransformPoint(world);
            if (belly)
            {
                float limit = FleshSolverMath.BellyLocalTravel(weight, ParamsRef.Bones.GetAmp(flesh.BoneIndex),
                    FleshTuning.GetMotionTarget(ParamsRef));
                flesh.Bone.localPosition = flesh.BaseLocal + BellyDanceOffset(flesh.Parent, flesh.BaseLocal,
                    flesh.Bone.localPosition - flesh.BaseLocal, flesh.BellyRestWorld, limit);
                flesh.LastApplied = character.InverseTransformDirection(flesh.Bone.position - flesh.Parent.TransformPoint(flesh.BaseLocal));
            }
            if (IsNan(flesh.Bone.localPosition)) { ResetFleshBoneState(flesh); continue; }
            flesh.LastAppliedLocal = flesh.Bone.localPosition - flesh.BaseLocal;
            if (_collectMetricsThisFrame) RecordMetric(flesh.LastApplied);
        }

        for (int i = 0; i < _bones.Count; i++)
        {
            FleshBone flesh = _bones[i];
            if (!flesh.PhysicsActive) continue;
            float rotAmp = ParamsRef.Bones.GetRotAmp(flesh.BoneIndex) * (thigh ? 0.40f : 1f);
            if (rotAmp > 0f && weight > 0f)
            {
                if (ParamsRef.Bones.GetRotCalc(flesh.BoneIndex) && flesh.AimChild != null)
                {
                    Quaternion baseWorldRot = flesh.Parent.rotation * flesh.AnimatedRotLocal;
                    // The calf is attached across a moving hinge. Compare the
                    // simulated segment with this frame's unmodified segment.
                    Vector3 rest = thigh && flesh.Next != null
                        ? flesh.Next.FrameBase - flesh.FrameBase : baseWorldRot * flesh.RestDirLocal;
                    flesh.Bone.rotation = AimRotation(baseWorldRot, rest,
                        flesh.AimChild.position - flesh.Bone.position, rotAmp);
                }
                else
                {
                    Vector3 tilt = Vector3.Lerp(flesh.PreviousTilt, flesh.RotSmoothed, frame.Alpha);
                    tilt = Vector3.ClampMagnitude(tilt * (outputScale * rotAmp / 0.25f), 20f * rotAmp);
                    flesh.Bone.localRotation = flesh.AnimatedRotLocal * Quaternion.Euler(tilt);
                }
            }
            if (flesh.Leg != null)
            {
                flesh.Bone.localRotation = flesh.Leg.ProtectRotation(flesh.AnimatedRotLocal,
                    flesh.Bone.localRotation, flesh.BoneIndex);
                flesh.LegLayer.Record(flesh.Bone, flesh.Parent, flesh.BaseLocal, flesh.AnimatedRotLocal);
            }
            if (IsBadQuat(flesh.Bone.localRotation)) ResetFleshBoneState(flesh);
            flesh.LastSetRotLocal = flesh.Bone.localRotation;
        }
        if (ThighPhysicsControllerPlugin.DebugLogFlesh.Value && _time - _springLogTime >= 2f)
        {
            _springLogTime = _time;
            for (int i = 0; i < _bones.Count; i++)
                UnityEngine.Debug.Log("Flesh spring [" + _bones[i].Bone.name + "] applied=" +
                    _bones[i].LastApplied.ToString("F5") + " steps=" + frame.Count);
        }
    }

    private static Vector3 AngularDelta(Quaternion previous, Quaternion current)
    {
        Quaternion change = current * Quaternion.Inverse(previous);
        float angle;
        Vector3 axis;
        change.ToAngleAxis(out angle, out axis);
        return axis * FleshSolverMath.NormalizeSignedAngle(angle);
    }

    private static Quaternion AimRotation(Quaternion baseRotation, Vector3 rest, Vector3 aim, float rotAmp)
    {
        if (rest.sqrMagnitude < 1e-8f || aim.sqrMagnitude < 1e-8f) return baseRotation;
        Quaternion alignment = Quaternion.FromToRotation(rest, aim);
        float angle;
        Vector3 axis;
        alignment.ToAngleAxis(out angle, out axis);
        float influence = FleshSolverMath.NormalizeSignedAngle(angle) * (2f * rotAmp);
        return Quaternion.AngleAxis(Mathf.Clamp(influence, -12f, 12f), axis) * baseRotation;
    }

    private void UpdateChainPhysics(FleshSimulationFrame frame, float dt)
    {
        if (!_chainsBuilt) BuildChains();
        Transform character = ChaControlRef == null ? null : ChaControlRef.transform;
        if (character == null) return;
        _chainTime += dt;
        ChainParams parameters = ParamsRef.Chain;
        float motion = FleshTuning.GetMotionTarget(ParamsRef);
        float range = FleshSolverMath.TargetRangeScale(parameters.Weight, motion);
        // Simulate relative to the animated pose. Strength is applied once on
        // output, while motion gain and inertia control only the animated drive.
        bool thigh = _partId == FleshPartId.Thigh;
        bool belly = _partId == FleshPartId.Belly;
        // Tight bellies use low inertia. Keep braking and settling firm while still
        // coupling a dance accent into the tissue (zero inertia still means no drive).
        float drive = belly ? (float)Math.Sqrt(parameters.Inert) : ParamsRef.MotionGain * parameters.Inert;
        float bellyGain = belly ? FleshSolverMath.BellyDrive(ParamsRef.MotionGain) : 1f;
        const float step = FleshSimulationFrame.Step;
        float retention = FleshChainSolver.ComputeVelocityRetention(parameters, step) * (belly ? 0.58f : 1f);
        float axial = FleshChainSolver.ComputeSegmentAxialStrength(parameters, step);
        float lateral = FleshChainSolver.ComputeSegmentLateralStrength(parameters, step);
        float singleReturn = FleshChainSolver.ComputeSingleParticleReturnStrength(parameters, step);
        float thighReturn = thigh ? FleshSpringSolver.ThighReturn(parameters.Elasticity,
            parameters.Stiffness, parameters.JitterFreq) : 0f;
        Vector3 gravity = new Vector3(0f, -parameters.Gravity * 0.016f, 0f);
        if (thigh)
        {
            // Ease the return as inertia rises. Scale gravity with the restoring
            // force so the rest displacement (gravity / return) stays unchanged.
            float blend = Mathf.InverseLerp(0.40f, 0.62f, parameters.Inert);
            float rate = Mathf.Lerp(1f, 0.67f, blend);
            thighReturn *= rate;
            gravity *= rate;
            retention *= 0.90f;
            drive *= Mathf.Lerp(1f, 0.70f, blend);
        }
        Vector3 bellySag = belly ? gravity * ((1f - singleReturn) / Mathf.Max(0.01f, singleReturn)) : Vector3.zero;
        if (belly) gravity = Vector3.zero;
        bool yieldRotations = TimelineConstraintBridge.ShouldYieldChainRotations(character);
        if (yieldRotations != _constraintSafeRotationsLastFrame)
        {
            _constraintSafeRotationsLastFrame = yieldRotations;
            UnityEngine.Debug.Log("SOMA_CHAIN_CONSTRAINT_SAFE part=" + PartId +
                " action=" + (yieldRotations ? "yield_rotation_keep_position" : "resume_rotation"));
        }
        for (int i = 0; i < _chains.Count; i++)
        {
            SideChain chain = _chains[i];
            if (chain.Anchor == null || chain.Particles.Count == 0) continue;
            if (chain.Particles[0].Bone == null) { BuildChains(); break; }
            Vector3 anchor = chain.Anchor.position;
            Quaternion rotation = chain.Anchor.rotation;
            Vector3 translation = anchor - chain.PrevAnchorPos;
            Vector3 turnDelta = AngularDelta(chain.PrevAnchorRot, rotation);
            bool cut = PrepareCleanChainBaseFrame(chain) ||
                (thigh && chain.Leg.Discontinuous) ||
                FleshSolverMath.IsPoseCut(translation, chain.LastMoveVelocity, dt, FleshSolverMath.ChainTeleportDistance) ||
                FleshSolverMath.IsPoseCut(turnDelta, chain.LastTurnVelocity, dt, FleshSolverMath.ChainTeleportAngle);
            if (cut) ReanchorWholeChain(chain);
            chain.LastMoveVelocity = translation / dt;
            chain.LastTurnVelocity = turnDelta / dt;
            if (cut) continue;

            bool valid = true;
            for (int j = 0; j < chain.Particles.Count; j++)
            {
                ChainParticle p = chain.Particles[j];
                if (p.Bone == null) { valid = false; break; }
                if (p.Bone.parent != p.ParentBone) FleshStateReset.ReanchorChain(p);
                if (IsNan(p.Position) || IsNan(p.PrevPosition) ||
                    IsNan(p.Bone.localPosition) || IsBadQuat(p.Bone.localRotation))
                    ResetChainParticle(p);
                p.PreviousFrameBase = p.FrameBase;
                p.FrameBase = p.Bone.position;
                if (IsNan(p.FrameBase)) { valid = false; break; }
                if (thigh) AdvanceThighParticle(p, frame, drive, retention, thighReturn, gravity, range);
            }
            if (!valid) { BuildChains(); break; }
            bool single = chain.Particles.Count == 1;
            for (int tick = 0; !thigh && tick < frame.Count; tick++)
            {
                float fraction = frame.Fraction(tick);
                Vector3 sampleAnchor = Vector3.Lerp(chain.PrevAnchorPos, anchor, fraction);
                Quaternion sampleRotation = Quaternion.Slerp(chain.PrevAnchorRot, rotation, fraction);
                Vector3 angular = AngularDelta(chain.SimAnchorRot, sampleRotation);
                Vector3 move = sampleAnchor - chain.SimAnchorPos;
                chain.SimAnchorPos = sampleAnchor;
                chain.SimAnchorRot = sampleRotation;
                for (int j = 0; j < chain.Particles.Count; j++)
                {
                    ChainParticle p = chain.Particles[j];
                    Vector3 target = Vector3.Lerp(p.PreviousFrameBase, p.FrameBase, fraction);
                    Vector3 carry = target - p.SimBase;
                    p.SimBase = target;
                    float amp = ParamsRef.ChainBones.GetAmp(p.BoneIndex);
                    p.PreviousOutput = p.Output;
                    if ((!single && j == 0) || amp <= 0f)
                    {
                        p.Position = p.PrevPosition = target;
                        p.Output = p.FilterInput = Vector3.zero;
                        continue;
                    }
                    p.Position += carry;
                    p.PrevPosition += carry;
                    FleshChainSolver.Integrate(p, sampleAnchor, move, angular, gravity, 1f, -drive, step, retention);
                    if (single)
                        FleshChainSolver.ApplySingleParticleReturn(p, target, singleReturn);
                    else
                    {
                        ChainParticle parent = chain.Particles[j - 1];
                        Vector3 rest = target - parent.SimBase;
                        p.RestLength = rest.magnitude;
                        FleshChainSolver.ApplySegmentReturn(p, parent, rest, axial, lateral, parameters.Stiffness);
                    }
                    float distal = !single && p.BoneIndex == _distalIndex ? 0.6f : 1f;
                    FleshChainSolver.ApplyLeash(p, target, (0.03f + 0.012f * amp) * distal * (belly ? 1f : range));
                    Vector3 output = p.Position - target;
                    p.Output = belly ? FleshSolverMath.FilterBellyOutput(
                        ref p.FilterInput, p.Output, output * bellyGain) : output;
                }
            }
            chain.PrevAnchorPos = anchor;
            chain.PrevAnchorRot = rotation;
            WriteChainOutputs(chain, character, frame.Alpha, parameters.Weight, range, yieldRotations, bellySag);
        }
        if (ThighPhysicsControllerPlugin.DebugLogFlesh.Value && _chainTime - _chainLogTime >= 2f)
        {
            UnityEngine.Debug.Log("Flesh chain params: weight=" + parameters.Weight +
                " motion=" + motion + " inert=" + parameters.Inert + " steps=" + frame.Count);
            _chainLogTime = _chainTime;
        }
    }

    private void AdvanceThighParticle(ChainParticle p, FleshSimulationFrame frame,
        float drive, float retention, float restore, Vector3 gravity, float range)
    {
        if (ParamsRef.ChainBones.GetAmp(p.BoneIndex) <= 0f)
        {
            p.Output = p.PreviousOutput = p.FilterInput = p.ThighHistory = Vector3.zero;
            p.HasThighTravel = false;
            p.SimBase = p.FrameBase;
            return;
        }

        const float step = FleshSimulationFrame.Step;
        for (int tick = 0; tick < frame.Count; tick++)
        {
            // Differentiate the *fixed-clock* pose instead of a variable-length
            // render frame. Travel already includes dt, so no divisions by dt.
            Vector3 sample = Vector3.Lerp(p.PreviousFrameBase, p.FrameBase, frame.Fraction(tick));
            Vector3 travel = sample - p.SimBase;
            p.SimBase = sample;
            if (!p.HasThighTravel)
            {
                p.PreviousThighTravel = p.ThighTravel = travel;
                p.HasThighTravel = true;
            }
            // Average successive velocity changes before clipping. This cancels
            // alternating impulses when a 30 Hz animation holds every other tick.
            Vector3 delta = (travel - p.PreviousThighTravel) * 0.5f;
            p.PreviousThighTravel = p.ThighTravel;
            p.ThighTravel = travel;
            p.FilterInput = Vector3.Lerp(p.FilterInput, Vector3.ClampMagnitude(delta, 40f * step * step), 0.66f);
            p.ThighHistory = p.PreviousOutput;
            // Dissipate extra energy near the travel limit without damping small movements.
            float excess = Mathf.Clamp01((p.Output.sqrMagnitude / (range * range) - 0.0004f) / 0.0016f);
            float keep = retention * (1f - 0.20f * excess);
            p.Output = FleshSpringSolver.StepThigh(p.Output, ref p.PreviousOutput,
                gravity - p.FilterInput * drive, keep, restore, 0.05f * range);
        }
    }

    private void WriteChainOutputs(SideChain chain, Transform character, float alpha,
        float weight, float range, bool yieldRotations, Vector3 bellySag)
    {
        bool single = chain.Particles.Count == 1;
        bool thigh = _partId == FleshPartId.Thigh;
        bool belly = _partId == FleshPartId.Belly;
        Quaternion toBody = thigh ? Quaternion.Inverse(character.rotation) : Quaternion.identity;
        Vector3 bellyRestWorld = Vector3.zero;
        for (int j = 0; j < chain.Particles.Count; j++)
        {
            ChainParticle p = chain.Particles[j];
            float amp = ParamsRef.ChainBones.GetAmp(p.BoneIndex);
            Vector3 axes = ParamsRef.ChainBones.GetAxis(p.BoneIndex);
            float distal = !single && p.BoneIndex == _distalIndex ? 0.6f : 1f;
            float limit = (0.02f + 0.01f * amp) * distal * range;
            if (thigh)
            {
                if (p.BoneIndex == 0) limit *= 0.55f;
                Vector3 bounded = FleshChainSolver.InterpolateThigh(p, alpha, toBody, axes * (amp * weight), limit);
                p.VisibleOffset = chain.Leg.Protect(character.TransformDirection(bounded), p.BoneIndex);
                continue;
            }
            Vector3 output = Vector3.Lerp(p.PreviousOutput, p.Output, alpha);
            Vector3 local = character.InverseTransformDirection(belly ? output + bellySag : output);
            local = Vector3.Scale(local, axes) * (amp * weight);
            p.VisibleOffset = character.TransformDirection(Vector3.ClampMagnitude(local, limit));
            if (belly)
            {
                // Only cf_s_waist01 is simulated for the abdomen.
                Vector3 sag = Vector3.Scale(character.InverseTransformDirection(bellySag), axes) * (amp * weight);
                bellyRestWorld = character.TransformDirection(Vector3.ClampMagnitude(sag, limit));
            }
        }
        for (int j = 0; j < chain.Particles.Count; j++)
        {
            ChainParticle p = chain.Particles[j];
            Transform parent = p.Bone.parent;
            bool canAim = j + 1 < chain.Particles.Count && ParamsRef.ChainBones.GetRotCalc(p.BoneIndex);
            float rotAmp = ParamsRef.ChainBones.GetRotAmp(p.BoneIndex) * (thigh ? 0.35f : 1f);
            float amp = ParamsRef.ChainBones.GetAmp(p.BoneIndex);
            bool aim = canAim && !yieldRotations && rotAmp > 0f && amp > 0f;
            Vector3 translation = p.VisibleOffset * (aim && !thigh ? 0.5f : 1f);
            if (single || j > 0 || (thigh && amp > 0f))
            {
                Vector3 baseWorld = parent == null ? p.BaseLocal : parent.TransformPoint(p.BaseLocal);
                p.Bone.position = (thigh && amp > 0f ? p.FrameBase : baseWorld) + translation;
                if (belly)
                {
                    float limit = FleshSolverMath.BellyLocalTravel(weight, amp, FleshTuning.GetMotionTarget(ParamsRef));
                    Vector3 offset = BellyDanceOffset(parent, p.BaseLocal, p.Bone.localPosition - p.BaseLocal,
                        bellyRestWorld, limit);
                    p.Bone.localPosition = FleshSolverMath.ClampBellyLocal(p.SafeBaseLocal, p.BaseLocal + offset);
                    p.VisibleOffset = p.Bone.position - baseWorld;
                }
                p.LastAppliedLocal = p.Bone.localPosition - p.BaseLocal;
                if (_collectMetricsThisFrame) RecordMetric(character.InverseTransformDirection(belly ? p.VisibleOffset : translation));
            }
            if (!yieldRotations && rotAmp > 0f && amp > 0f && weight > 0f)
            {
                if (aim)
                {
                    ChainParticle child = chain.Particles[j + 1];
                    Vector3 rest = child.FrameBase - p.FrameBase;
                    Quaternion baseRot = parent == null ? p.BaseRotLocal : parent.rotation * p.BaseRotLocal;
                    p.Bone.rotation = AimRotation(baseRot, rest, rest + child.VisibleOffset - p.VisibleOffset,
                        rotAmp * amp);
                }
                else
                {
                    Vector3 offset = character.InverseTransformDirection(p.VisibleOffset);
                    Vector3 tilt = new Vector3(offset.z, 0f, -offset.x) * (400f * rotAmp);
                    p.Bone.localRotation = p.BaseRotLocal * Quaternion.Euler(Vector3.ClampMagnitude(tilt, 20f * rotAmp));
                }
                if (thigh) p.Bone.localRotation = chain.Leg.ProtectRotation(p.BaseRotLocal, p.Bone.localRotation, p.BoneIndex);
                p.LastAppliedRotLocal = Quaternion.Inverse(p.BaseRotLocal) * p.Bone.localRotation;
            }
            if (IsNan(p.Bone.localPosition) || IsBadQuat(p.Bone.localRotation)) ResetChainParticle(p);
            else if (p.LegBone != null) p.LegBone.LegLayer.Record(p.Bone, parent, p.BaseLocal, p.BaseRotLocal);
        }
    }

    private static Vector3 BellyDanceOffset(Transform parent, Vector3 baseLocal, Vector3 offset,
        Vector3 restWorld, float limit)
    {
        Vector3 restLocal = parent == null ? restWorld :
            parent.InverseTransformPoint(parent.TransformPoint(baseLocal) + restWorld) - baseLocal;
        Vector3 rest = FleshSolverMath.LimitBellyMotion(restLocal, limit);
        Vector3 moving = FleshSolverMath.LimitBellyMotion(offset, limit);
        return Vector3.ClampMagnitude(rest + 1.8f * (moving - rest), FleshSolverMath.BellyTotalOffsetLimit);
    }

    private static void ResetChainInputHistory(SideChain chain)
    {
        chain.LastMoveVelocity = chain.LastTurnVelocity = Vector3.zero;
        chain.SimAnchorPos = chain.PrevAnchorPos;
        chain.SimAnchorRot = chain.PrevAnchorRot;
    }

    private bool PrepareCleanChainBaseFrame(SideChain chain)
    {
        bool resetRequired = false;
        for (int i = 0; i < chain.Particles.Count; i++)
        {
            ChainParticle particle = chain.Particles[i];
            if (particle == null || particle.Bone == null)
            {
                continue;
            }
            Vector3 expectedLocal = particle.BaseLocal + particle.LastAppliedLocal;
            if (particle.LegBone != null || (particle.Bone.localPosition - expectedLocal).sqrMagnitude > 0.000001f)
            {
                Vector3 incomingLocal = particle.Bone.localPosition;
                if ((incomingLocal - particle.BaseLocal).sqrMagnitude >
                    FleshSolverMath.ChainTeleportDistance *
                    FleshSolverMath.ChainTeleportDistance)
                {
                    resetRequired = true;
                }
                if (_partId == FleshPartId.Belly)
                {
                    Vector3 safeLocal = FleshSolverMath.ClampBellyBase(
                        particle.SafeBaseLocal, incomingLocal);
                    if ((safeLocal - incomingLocal).sqrMagnitude > 0.00000001f)
                    {
                        // Write the guarded value before re-anchoring so the reset
                        // cannot capture the unsafe incoming position again.
                        incomingLocal = safeLocal;
                        particle.Bone.localPosition = safeLocal;
                        resetRequired = true;
                    }
                }
                particle.BaseLocal = incomingLocal;
            }
            else
            {
                // Remove Soma's previous local offset before evaluating any child.
                // Otherwise a deformed parent shifts/rotates the child's world base
                // and the chain slowly feeds its own output back into its rest pose.
                particle.Bone.localPosition = particle.BaseLocal;
            }
            Quaternion expectedRot = particle.BaseRotLocal * particle.LastAppliedRotLocal;
            if (particle.LegBone != null || Quaternion.Angle(particle.Bone.localRotation, expectedRot) >
                ExternalRotationThreshold)
            {
                Quaternion incomingRot = particle.Bone.localRotation;
                if (Quaternion.Angle(incomingRot, particle.BaseRotLocal) >
                    FleshSolverMath.ChainTeleportAngle)
                {
                    resetRequired = true;
                }
                particle.BaseRotLocal = incomingRot;
            }
            else
            {
                particle.Bone.localRotation = particle.BaseRotLocal;
            }
            particle.LastAppliedLocal = Vector3.zero;
            particle.LastAppliedRotLocal = Quaternion.identity;
        }
        return resetRequired;
    }

    private void ReanchorWholeChain(SideChain chain)
    {
        _metricReanchors++;
        for (int i = 0; i < chain.Particles.Count; i++)
        {
            ChainParticle particle = chain.Particles[i];
            if (particle != null && particle.Bone != null)
            {
                FleshStateReset.ReanchorChain(particle);
            }
        }
        if (chain.Anchor != null)
        {
            chain.PrevAnchorPos = chain.Anchor.position;
            chain.PrevAnchorRot = chain.Anchor.rotation;
        }
        ResetChainInputHistory(chain);
    }
}
