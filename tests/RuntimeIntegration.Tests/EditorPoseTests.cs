using ThighPhysicsController;
using UnityEngine;

internal static partial class Program
{
    private static void ArmEditorSnapshots()
    {
        foreach (bool chain in new[] { true, false })
        {
            var go = new GameObject("arms");
            var cha = go.AddComponent<ChaControl>();
            var joint = Bone(go.transform, "cf_j_arm00_L", Vector3.zero);
            Bone(joint, "cf_s_arm01_L", new Vector3(.03f, 0, 0));
            var arm = Bone(joint, "cf_s_arm02_L", new Vector3(.12f, 0, 0));
            Bone(joint, "cf_s_arm03_L", new Vector3(.21f, 0, 0));
            var jiggle = go.AddComponent<ThighFleshJiggle>();
            var p = FleshTuning.CreateFeelPreset(FleshPartId.Arm, FleshFeelPreset.Natural);
            p.GamePhysics = chain;
            jiggle.Initialize(cha, p, FleshPartId.Arm);
            var owner = jiggle.FindEditorBone(arm);
            Assert(owner != null && jiggle.FindEditorBone(joint) == null, "arm ownership");
            var pos = arm.localPosition;
            var rot = arm.localRotation;
            Tick(jiggle, 60);
            Assert((arm.localPosition - pos).sqrMagnitude > 1e-10f, "no arm output");
            for (int i = 0; i < 10; i++)
            {
                var savedP = owner.Layer.InputPosition(arm, arm.localPosition);
                var savedR = owner.Layer.InputRotation(arm, arm.localRotation);
                Assert((savedP - pos).sqrMagnitude < 1e-12f, "position baked at " + i);
                Assert(FleshLocalLayer.SameRotation(savedR, rot), "rotation baked at " + i);
                // Emulate an absolute edit followed by reset on a later frame.
                arm.localRotation = Quaternion.Euler(new Vector3(0, 7, 0));
                Tick(jiggle, 8);
                arm.localRotation = savedR;
                arm.localPosition = savedP;
                Tick(jiggle, 20);
            }

            var micro = Quaternion.Euler(new Vector3(.09f, 0, 0));
            arm.localRotation = micro;
            arm.localPosition = new Vector3(pos.x + .0002f, arm.localPosition.y, arm.localPosition.z);
            jiggle.ClearDeformation();
            pos.x += .0002f;
            for (int i = 0; i < 4; i++)
            {
                p.GamePhysics = !p.GamePhysics;
                Tick(jiggle, 12);
                jiggle.ResetState();
                Assert((arm.localPosition - pos).sqrMagnitude < 1e-12f, "micro edit changed at handoff");
                Assert(FleshLocalLayer.SameRotation(arm.localRotation, micro), "authored rotation lost");
            }

            Tick(jiggle, 16);
            arm.parent = go.transform;
            var moved = arm.localPosition;
            var turned = arm.localRotation;
            jiggle.ClearDeformation();
            Assert((arm.localPosition - moved).sqrMagnitude == 0f &&
                FleshLocalLayer.SameRotation(arm.localRotation, turned), "released across reparenting");
        }
    }
}
