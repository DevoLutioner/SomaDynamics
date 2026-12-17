using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace ThighPhysicsController;

// An editor can take its snapshot after LateUpdate, including during a pause.
// Give only those reads the authored locals. Do not move the rendered bone,
// consume the layer, change the edit, or patch Unity's Transform globally.
internal static class EditorPose
{
    private const BindingFlags Methods = BindingFlags.Instance | BindingFlags.Public |
        BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    internal static void Install(Harmony harmony, BepInEx.Logging.ManualLogSource log)
    {
        if (harmony == null) return;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                Type modifier = assembly.GetType("KKABMX.Core.BoneModifier", false)
                    ?? assembly.GetType("KKSABMX.Core.BoneModifier", false);
                if (modifier != null) Patch(harmony, log, modifier,
                    "CollectBaseline", "CollectPartialBaseline");

                Type editor = assembly.GetType("HSPE.AMModules.BonesEditor", false);
                if (editor != null)
                {
                    // Earlier PE builds capture directly in SetBone*. Later builds
                    // also have Write* entry points shared with Timeline tracks.
                    Patch(harmony, log, editor, "GetBonePosition", "GetBoneRotation",
                        "SetBonePosition", "SetBoneRotation", "WritePosition", "WriteRotation",
                        "GUILogic", "LoadXml");
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Soma editor integration on " + assembly.GetName().Name + ": " + ex.Message);
            }
        }
    }

    private static void Patch(Harmony harmony, BepInEx.Logging.ManualLogSource log,
        Type owner, params string[] names)
    {
        var patch = new HarmonyMethod(typeof(EditorPose), nameof(ReplaceReads));
        int patched = 0;
        foreach (var method in owner.GetMethods(Methods))
        {
            if (Array.IndexOf(names, method.Name) < 0 || method.IsAbstract || method.ContainsGenericParameters)
                continue;
            try
            {
                harmony.Patch(method, transpiler: patch);
                patched++;
            }
            catch (Exception ex)
            {
                log.LogWarning("Soma editor hook " + owner.Name + "." + method.Name + ": " + ex.Message);
            }
        }
        log.LogInfo("Soma editor hooks on " + owner.Assembly.GetName().Name + ": " + patched);
    }

    private static IEnumerable<CodeInstruction> ReplaceReads(IEnumerable<CodeInstruction> instructions)
    {
        var pos = typeof(Transform).GetProperty("localPosition").GetGetMethod();
        var rot = typeof(Transform).GetProperty("localRotation").GetGetMethod();
        var readPosition = AccessTools.Method(typeof(EditorPose), nameof(Position));
        var readRotation = AccessTools.Method(typeof(EditorPose), nameof(Rotation));
        foreach (var instruction in instructions)
        {
            // Keep labels and exception blocks on the original instruction.
            if (instruction.opcode == OpCodes.Callvirt || instruction.opcode == OpCodes.Call)
            {
                if (pos.Equals(instruction.operand) || rot.Equals(instruction.operand))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = pos.Equals(instruction.operand) ? readPosition : readRotation;
                }
            }
            yield return instruction;
        }
    }

    private static FleshBone Find(Transform target)
    {
        var controllers = ThighPhysicsControllerPlugin.Controllers;
        for (int i = 0; i < controllers.Count; i++)
        {
            var controller = controllers[i];
            if (!controller) continue;
            var bone = controller.FindEditorBone(target);
            if (bone != null) return bone;
        }
        return null;
    }

    private static Vector3 Position(Transform target)
    {
        Vector3 live = target.localPosition;
        var bone = Find(target);
        return bone == null ? live : bone.Layer.InputPosition(target, live);
    }

    private static Quaternion Rotation(Transform target)
    {
        Quaternion live = target.localRotation;
        var bone = Find(target);
        return bone == null ? live : bone.Layer.InputRotation(target, live);
    }
}
