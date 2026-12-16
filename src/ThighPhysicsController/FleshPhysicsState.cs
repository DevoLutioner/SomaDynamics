using System.Collections.Generic;
using UnityEngine;

namespace ThighPhysicsController;

/// <summary>Mutable runtime state owned by the spring solver for one flesh bone.</summary>
internal sealed class FleshBone
{
    public Transform Bone;
    public Transform Parent;
    public Transform AimChild;
    public FleshBone Next;
    public FleshLegPose Leg;
    public FleshLegLayer LegLayer;
    public Vector3 RestDirLocal;
    public Vector3 PristineLocal;
    public Quaternion PristineRot;
    public Quaternion AnimatedRotLocal;
    public Quaternion LastSetRotLocal;
    public Vector3 PristineScale;
    public Vector3 BaseLocal;
    public Vector3 Offset;
    public Vector3 PrevOffset;
    public Vector3 PrevBaseWorld;
    public Vector3 FrameVelocity;
    public Vector3 ObservedVelocity;
    public Vector3 RenderPreviousOffset;
    public Vector3 FilteredOffset;
    public Vector3 FilterInput;
    public Vector3 AccelSmoothed;
    public Vector3 PendingAcceleration;
    public float PreviousDt = 1f / 60f;
    public Vector3 PreviousTilt;
    public int BoneIndex;
    public Vector3 LastApplied;
    public Vector3 BellyRestWorld;
    public Vector3 FrameBase;
    public Vector3 LastAppliedLocal;
    public Vector3 RotSmoothed;
    public bool PhysicsActive;
    public Quaternion PrevParentRot;
    public Vector3 AngularVelBody;
    public float DriftWatchTime;
    public float LastReanchorTime;
    public Vector3 PoseSampleLocal;
    public Quaternion PoseSampleRot;
}

/// <summary>Mutable Verlet state owned by the chain solver for one flesh bone.</summary>
internal sealed class ChainParticle
{
    public FleshBone LegBone;
    public Transform Bone;
    public Transform ParentBone;
    public float RestLength;
    public int BoneIndex;
    public Vector3 Position;
    public Vector3 PrevPosition;
    public float PreviousDt = 1f / 60f;
    public Vector3 LastAppliedLocal;
    public Vector3 PreviousFrameBase;
    public Vector3 ThighTravel, PreviousThighTravel, ThighHistory;
    public bool HasThighTravel;
    public Vector3 FrameBase;
    public Vector3 SimBase;
    public Vector3 PreviousOutput;
    public Vector3 FilterInput;
    public Vector3 Output;
    public Vector3 VisibleOffset;
    public Vector3 BaseLocal;
    /// <summary>
    /// Stable rest position captured when the skeleton/body shape is rebuilt.
    /// Unlike BaseLocal, ordinary per-frame external writes do not advance it.
    /// </summary>
    public Vector3 SafeBaseLocal;
    public Quaternion BaseRotLocal;
    public Quaternion LastAppliedRotLocal;
}

/// <summary>One anchored left, right, or unpaired chain.</summary>
internal sealed class SideChain
{
    public FleshLegPose Leg;
    public Transform Anchor;
    public Vector3 PrevAnchorPos;
    public Quaternion PrevAnchorRot;
    public Vector3 SimAnchorPos;
    public Vector3 LastMoveVelocity;
    public Vector3 LastTurnVelocity;
    public Quaternion SimAnchorRot;
    public readonly List<ChainParticle> Particles = new List<ChainParticle>();
}
