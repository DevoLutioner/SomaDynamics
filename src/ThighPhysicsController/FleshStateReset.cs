using UnityEngine;

namespace ThighPhysicsController;

/// <summary>
/// Canonical runtime-state reset. Every recovery path must clear the same velocity,
/// rotation, drift and last-write fields so stale state cannot survive only because
/// a reset was triggered by a different condition.
/// </summary>
internal static class FleshStateReset
{
    public static void Spring(FleshBone state, Vector3 baseLocal)
    {
        Transform bone = state.Bone;
        state.BaseLocal = baseLocal;
        state.Offset = Vector3.zero;
        state.PrevOffset = Vector3.zero;
        state.AccelSmoothed = state.PendingAcceleration = Vector3.zero;
        state.RotSmoothed = Vector3.zero;
        state.AngularVelBody = Vector3.zero;
        state.PreviousTilt = Vector3.zero;
        state.RenderPreviousOffset = state.FilteredOffset = state.FilterInput = Vector3.zero;
        state.PrevBaseWorld = bone.position;
        state.FrameBase = bone.position;
        state.FrameVelocity = state.ObservedVelocity = Vector3.zero;
        state.PreviousDt = 1f / 60f;
        state.LastApplied = Vector3.zero;
        state.LastAppliedLocal = Vector3.zero;
        state.DriftWatchTime = 0f;
        state.PhysicsActive = false;
        state.PrevParentRot = bone.parent == null
            ? Quaternion.identity
            : bone.parent.rotation;
    }

    public static void Chain(ChainParticle state)
    {
        state.FrameBase = state.PreviousFrameBase = state.SimBase = state.Bone.position;
        state.Position = state.PrevPosition = state.SimBase;
        state.ThighTravel = state.PreviousThighTravel = state.ThighHistory = Vector3.zero;
        state.HasThighTravel = false;
        state.Output = state.PreviousOutput = state.FilterInput = Vector3.zero;
        state.PreviousDt = 1f / 60f;
        state.LastAppliedLocal = Vector3.zero;
        state.LastAppliedRotLocal = Quaternion.identity;
    }

    public static Vector3 ReanchorChain(ChainParticle state)
    {
        Transform bone = state.Bone;
        Transform parent = bone.parent;
        state.ParentBone = parent;
        state.BaseLocal = bone.localPosition;
        state.BaseRotLocal = bone.localRotation;
        Vector3 worldBase = parent == null
            ? bone.position
            : parent.TransformPoint(state.BaseLocal);
        state.FrameBase = state.PreviousFrameBase = state.SimBase = worldBase;
        state.Position = state.PrevPosition = worldBase;
        state.ThighTravel = state.PreviousThighTravel = state.ThighHistory = Vector3.zero;
        state.HasThighTravel = false;
        state.Output = state.PreviousOutput = state.FilterInput = Vector3.zero;
        state.PreviousDt = 1f / 60f;
        state.LastAppliedLocal = Vector3.zero;
        state.LastAppliedRotLocal = Quaternion.identity;
        return worldBase;
    }
}
