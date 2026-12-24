using System;
using System.Reflection;
using ThighPhysicsController;
using UnityEngine;

internal static partial class Program
{
    private enum RefreshWindow { Update, EndOfFrame, Paused }

    private static void RegisterShapeBodyTests()
    {
        Run("#22 stationary Spring slider", () => ShapeBody(false, false, RefreshWindow.Update));
        foreach (bool chain in new[] { false, true })
            foreach (RefreshWindow window in Enum.GetValues<RefreshWindow>())
                Run($"#22 moving {(chain ? "Chain" : "Spring")} {window}", () => ShapeBody(chain, true, window));
    }

    private static void ShapeBody(bool chain, bool moving, RefreshWindow window)
    {
        var root = new GameObject("shape");
        var hip = Bone(root.transform, "cf_j_thigh00_L", Vector3.zero);
        var knee = Bone(hip, "cf_j_leg01_L", new Vector3(0, -.36f, 0));
        Bone(knee, "cf_j_leg03_L", new Vector3(0, -.34f, 0));
        var spine = Bone(root.transform, "cf_j_spine03", Vector3.zero);
        var arm = Bone(root.transform, "cf_j_arm00_L", Vector3.zero);
        var bones = new[] {
            Bone(hip, "cf_s_thigh01_L", new Vector3(0, -.02f, 0)),
            Bone(hip, "cf_s_thigh02_L", new Vector3(0, -.17f, 0)),
            Bone(hip, "cf_s_thigh03_L", new Vector3(0, -.28f, 0)),
            Bone(knee, "cf_s_leg02_L", new Vector3(.003f, -.19f, 0)),
            Bone(spine, "cf_s_waist01", new Vector3(.002f, 0, .01f)),
            Bone(arm, "cf_s_arm01_L", new Vector3(.03f, 0, 0)),
            Bone(arm, "cf_s_arm02_L", new Vector3(.12f, 0, 0)),
            Bone(arm, "cf_s_arm03_L", new Vector3(.21f, 0, 0))
        };
        var rest = Array.ConvertAll(bones, b => b.localPosition);
        var shape = (Vector3[])rest.Clone();
        var rotation = Quaternion.Euler(new Vector3(0, .1f, 0));
        foreach (var b in bones) b.localRotation = rotation;

        var owner = root.AddComponent<ThighController>();
        owner.ChaControl = root.AddComponent<ChaControl>();
        foreach (var part in new[] { FleshPartId.Thigh, FleshPartId.Arm, FleshPartId.Belly })
        {
            var p = FleshTuning.CreateFeelPreset(part, FleshFeelPreset.Natural);
            p.GamePhysics = chain;
            owner.SetParams(part, p);
        }
        owner.Apply(false);
        var parts = root.GetComponentsInChildren<ThighFleshJiggle>();
        var update = typeof(ThighFleshJiggle).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);
        var early = Array.ConvertAll(parts, p => update.CreateDelegate<Action>(p));
        var late = Array.ConvertAll(parts, p => LateUpdate.CreateDelegate<Action>(p));

        void CheckClean(int frame)
        {
            for (int i = 0; i < bones.Length; i++)
            {
                var b = bones[i];
                var error = (b.localPosition - shape[i]).magnitude;
                Assert(error < 1e-5f, $"{b.name} position drift {error} at {frame}");
                Assert(FleshLocalLayer.SameRotation(b.localRotation, rotation), $"{b.name} rotation drift at {frame}");
            }
        }

        void Refresh(int frame)
        {
            // The same controller call runs in both prefixes, even when nested.
            long before = GC.GetAllocatedBytesForCurrentThread();
            owner.ReleasePhysicsLayer();
            owner.ReleasePhysicsLayer();
            Assert(GC.GetAllocatedBytesForCurrentThread() == before, "shape release allocated");
            CheckClean(frame);
            // ShapeBodyInfoFemale writes XZ on thighs, YZ on calf/waist, XY/YZ/Y on arms.
            float edit = moving ? .0003f * (float)Math.Sin(.12f * frame) : 0;
            for (int i = 0; i < bones.Length; i++)
            {
                var v = bones[i].localPosition;
                // Vary only a written axis. A stale whole-vector comparison
                // would either discard this small edit or retain skipped axes.
                if (i < 3) shape[i].x = rest[i].x + edit;
                else shape[i].y = rest[i].y + edit;
                if (i < 3 || i == 5) v.x = shape[i].x;
                if (i >= 3) v.y = shape[i].y;
                if (i != 5 && i != 7) v.z = shape[i].z;
                bones[i].localPosition = v;
                if (i == 0 || i == 2 || i == 4) bones[i].localRotation = rotation;
                bones[i].localScale = Vector3.one;
            }
        }

        float savedDt = Time.deltaTime;
        int thighChanges = 0, bellyChanges = 0;
        Vector3 prevThigh = Vector3.zero, prevBelly = Vector3.zero;
        try
        {
            Time.deltaTime = 1f / 60f;
            for (int frame = 0; frame < 120; frame++)
            {
                Time.frameCount++;
                Time.realtimeSinceStartup += Time.deltaTime;
                foreach (var step in early) step();
                if (window == RefreshWindow.Update)
                {
                    CheckClean(frame); // Update must also work without help from the prefix.
                    Refresh(frame);
                }
                if (moving)
                    hip.localPosition = spine.localPosition = arm.localPosition =
                        new Vector3(.024f * (float)Math.Sin(.21f * frame), 0, .018f * (float)Math.Cos(.17f * frame));
                foreach (var step in late) step();
                var thigh = bones[1].localPosition - shape[1];
                var belly = bones[4].localPosition - shape[4];
                if ((thigh - prevThigh).magnitude > 1e-6f) thighChanges++;
                if (Math.Abs(belly.x - prevBelly.x) > 1e-6f) bellyChanges++;
                prevThigh = thigh;
                prevBelly = belly;
                if (window == RefreshWindow.Update) continue;
                if (window == RefreshWindow.Paused)
                {
                    Time.frameCount++;
                    Time.deltaTime = 0;
                    foreach (var step in early) step();
                    foreach (var step in late) step();
                    Assert((bones[1].localPosition - shape[1] - thigh).sqrMagnitude == 0, "pause consumed output");
                }
                Refresh(frame);
                Time.deltaTime = 1f / 60f;
            }
            owner.ReleasePhysicsLayer();
            CheckClean(120);
            if (moving)
                Assert(thighChanges > 100 && bellyChanges > 100, $"motion stalled: thigh={thighChanges}, belly X={bellyChanges}");
            else
                Assert(Math.Abs(prevThigh.y) > 1e-5f, "no static gravity to exercise skipped thigh Y");

            // A real edit to one axis after the solve must survive the prefix.
            Time.frameCount++;
            foreach (var step in early) step();
            foreach (var step in late) step();
            var waist = bones[4];
            var edited = waist.localPosition;
            shape[4].y += .001f;
            edited.y = shape[4].y;
            waist.localPosition = edited;
            owner.ReleasePhysicsLayer();
            CheckClean(121);
            foreach (var part in parts)
                if (part.PartId == FleshPartId.Belly) part.ClearDeformation();
            Assert((waist.localPosition - rest[4]).magnitude < 1e-5f, "belly clear lost pristine pose");
        }
        finally { Time.deltaTime = savedDt; }
    }
}
