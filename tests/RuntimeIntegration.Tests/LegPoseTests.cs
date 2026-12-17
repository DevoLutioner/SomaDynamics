using System;
using ThighPhysicsController;
using UnityEngine;

internal static partial class Program
{
    private static ThighFleshJiggle Leg(bool chain, out Transform hip, out Transform knee, out Transform mid, out Transform lower)
    {
        var go = new GameObject("test body");
        var cha = go.AddComponent<ChaControl>();
        hip = Bone(go.transform, "cf_j_thigh00_R", Vector3.zero);
        knee = Bone(hip, "cf_j_leg01_R", new Vector3(0, -.36f, 0));
        Bone(knee, "cf_j_leg03_R", new Vector3(0, -.34f, 0));
        Bone(hip,"cf_s_thigh01_R", new Vector3(0, -.02f, 0));
        mid = Bone(hip,"cf_s_thigh02_R", new Vector3(0, -.17f, 0));
        lower = Bone(hip,"cf_s_thigh03_R", new Vector3(0, -.28f, 0));
        Bone(knee, "cf_s_leg02_R", new Vector3(0, -.19f, 0));
        return CreatePart(cha, chain);
    }

    private static void FlexedSpring()
    {
        var j = Leg(false, out var h, out var k, out var m, out var l);
        j.ParamsRef.Gravity = 0;
        h.localRotation = Quaternion.Euler(new Vector3(95,8,12));
        k.localRotation = Quaternion.Euler(new Vector3(-126,0,0));
        Tick(j, 100);
        var error = Quaternion.Angle(l.localRotation,Quaternion.identity);
        Assert(error < .06f, "Spring added a static joint rotation " + error);
    }

    private static void ResetLayer()
    {
        var j = Leg(true, out var h, out var k, out var m, out var l);
        var clean = m.localPosition;
        for(int i=0;i<14;i++) { Tick(j, 10); j.ResetState(); }
        Assert((m.localPosition-clean).magnitude < .000002f, "reset captured its prior output " + (m.localPosition-clean).magnitude);
        for(int i=0;i<12;i++){j.ParamsRef.GamePhysics=!j.ParamsRef.GamePhysics; Tick(j,10);}
        j.PrepareForExternalPoseChange(2);
        Assert((m.localPosition-clean).magnitude < .000002f, "mode handoff moved the base");
    }

    private static void PreserveLegPose()
    {
        foreach(bool chain in new[]{true,false})
        {
            var j=Leg(chain,out var h,out var k,out var m,out var l);
            var original=m.localPosition;
            Tick(j,12);
            var rot=Quaternion.Euler(new Vector3(0,0,.17f));
            m.localPosition=new Vector3(.0012f,m.localPosition.y,m.localPosition.z);
            m.localRotation=rot;
            j.ClearDeformation();
            Assert((m.localPosition - new Vector3(.0012f,original.y,0)).magnitude<.000002f,"lost an external axis or retained gravity");
            Assert(Quaternion.Angle(m.localRotation,rot)<.05f,"lost small rotation");
            m.localPosition = new Vector3(.013f, -.175f,.002f);
            Tick(j,300);j.ClearDeformation();
            Assert((m.localPosition-new Vector3(.013f,-.175f,.002f)).magnitude<.000002f,"drift correction overwrote an authored pose");
        }
    }

    private static void EndFrameLegBaseline()
    {
        foreach (bool chain in new[] { true, false })
        {
            var j = Leg(chain, out var h, out var k, out var m, out var l);
            Vector3 input = m.localPosition;
            Tick(j, 28);
            Vector3 other = l.localPosition;
            Assert((m.localPosition - input).sqrMagnitude > 1e-10f, "fixture has no physical output");
            Assert(j.FindEditorBone(k) == null, "touched animation joint");
            m.localPosition = new Vector3(.004f, m.localPosition.y, m.localPosition.z);
            var owner = j.FindEditorBone(m); Assert(owner != null, "missed tracked leg");
            var visible = m.localPosition;
            var saved = owner.Layer.InputPosition(m, visible);
            Assert((m.localPosition - visible).sqrMagnitude == 0f, "editor read changed the displayed pose");
            Assert((owner.Layer.InputPosition(m, visible) - saved).sqrMagnitude == 0f, "editor consumed the layer");
            Assert((saved - new Vector3(.004f, input.y, input.z)).magnitude < .000002f, "dirty ABMX baseline");
            Assert((l.localPosition - other).sqrMagnitude < 1e-12f, "unrelated bone was reset");
            Tick(j, 5);
            m.localPosition = saved;
            j.PrepareForExternalPoseChange(2);
            Assert((m.localPosition - saved).sqrMagnitude < 1e-12f, "IK replay changed clean baseline");
        }
    }

    private static void LegFlexionEnvelope()
    {
        var root = new GameObject("leg frame").transform;
        foreach (float scale in new[] { .62f, 1.55f })
        {
            var h = Bone(root, "upper", Vector3.zero);
            var k = Bone(h, "hinge", new Vector3(0, -.36f * scale, 0));
            var a = Bone(k, "foot", new Vector3(0, -.34f * scale, 0));
            h.localRotation = Quaternion.Euler(new Vector3(74, -18, 42));
            var pose = new FleshLegPose(h, k, a);
            pose.Sample();
            Vector3 drive = new Vector3(.055f, -.082f, .064f);
            Assert((pose.Protect(drive, 2) - drive).sqrMagnitude < 1e-12f, "straight leg was damped");
            k.localRotation = Quaternion.Euler(new Vector3(-129, 0, 0));
            pose.Sample();
            Assert(pose.Discontinuous, "missed knee-only pose cut");
            pose.Sample();
            Assert(!pose.Discontinuous && !pose.Moving, "settled leg kept resetting");
            Assert((pose.Protect(drive, 0) - drive).sqrMagnitude < 1e-12f, "upper thigh was muted");
            foreach (int index in new[] { 2, 3 })
            {
                Vector3 v = pose.Protect(drive, index);
                Vector3 axis = (index == 2 ? k.position - h.position : a.position - k.position).normalized;
                float distance = .34f * scale * (index == 2 ? .0045f : .006f);
                float depth = Vector3.Dot(v, axis);
                Assert(Math.Abs(depth) <= distance * .251f, "axial collapse");
                float radial = (v - axis * depth).magnitude;
                Assert(radial > distance * .99f && radial < distance * 1.01f, "missing or excessive radial travel");
                var q = pose.ProtectRotation(Quaternion.identity, Quaternion.Euler(new Vector3(20, 20, 20)), index);
                Assert(Quaternion.Angle(Quaternion.identity, q) <= 1.01f, "rotation exceeded knee envelope");
            }
        }
    }

    private static void MovingShape()
    {
        var j=Leg(true,out var h,out var k,out var m,out var l);
        j.PrepareForExternalShapeChange(2);
        for(int i=0;i<20;i++){m.localPosition=new Vector3(.002f*i,-.17f,0);Tick(j,1);}
        m.localPosition=new Vector3(.046f,-.17f,0);
        Tick(j,6);j.ClearDeformation();
        Assert((m.localPosition-new Vector3(.046f,-.17f,0)).magnitude<.000002f,"restored an intermediate shape");
    }
}
