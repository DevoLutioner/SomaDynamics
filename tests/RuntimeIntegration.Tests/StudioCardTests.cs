using System;
using System.Collections.Generic;
using ExtensibleSaveFormat;
using ThighPhysicsController;
using UnityEngine;

internal static class StudioCardTests
{
    private static ThighController Actor(byte sex, byte face)
    {
        var root = new GameObject("copy");
        var actor = root.AddComponent<ThighController>();
        actor.ChaControl = root.AddComponent<ChaControl>();
        actor.ChaControl.chaFile.parameter.sex = sex;
        actor.ChaControl.chaFile.Looks = new byte[] { 33, face };
        actor.ReloadForTest(false);
        return actor;
    }

    internal static void Run(Action<string, Action> run)
    {
        run("panel follows late female loads and respects explicit selection", Selection);
        run("same-card edits are isolated and survive scene reload", SameCardEdits);
        run("optional coordinator preserves Timeline fallback when missing", MissingCoordinator);
    }

    private static void Selection()
    {
        ThighPhysicsControllerPlugin.MemoryProfiles.Clear();
        var male = Actor(0, 1);
        var roster = new List<ThighController> { male };
        var selection = new SomaCardSelection();
        if (selection.Resolve(roster) != male) throw new Exception("male fallback");
        var female = Actor(1, 1);
        roster.Add(female);
        if (selection.Resolve(roster) != female) throw new Exception("missed preferred actor");
        selection.Choose(male);
        if (selection.Resolve(roster) != male) throw new Exception("manual choice displaced");
        roster.Remove(male);
        if (selection.Resolve(roster) != female) throw new Exception("stale selection after removal");
    }

    private static void SameCardEdits()
    {
        ThighPhysicsControllerPlugin.MemoryProfiles.Clear();
        ThighPhysicsControllerPlugin.AutoApply.Value = true;
        ThighPhysicsControllerPlugin.ForceEnable.Value = true;
        ThighPhysicsControllerPlugin.RememberPerCharacter.Value = true;
        ThighPhysicsControllerPlugin.ApplyDefaultsToAllCharacters.Value = true;
        ThighPhysicsControllerPlugin.DefaultThighEnabled.Value = true;
        var a = Actor(1, 10);
        var b = Actor(1, 10);
        var other = Actor(1, 11);
        var roster = new List<ThighController> { a, b, other };
        if (!a.SameCard(b) || a.SameCard(other) || ReferenceEquals(a.Params, b.Params))
            throw new Exception("weak identity or shared tuning");

        // An edit should only update the body values that actually changed.
        var original = new PluginData { version = 7 };
        original.data["surface_enabled"] = true;
        original.data["unknown_key"] = 17;
        b.TestCardData = original;
        b.ArmParams.MotionGain = 2.57f;
        var edit = new SomaCardEdits();
        edit.Begin(a, SomaCardEdits.Body);
        a.Params.Enabled = false;
        a.Params.Chain.Weight = 1.23f;
        a.BreastProfile.Bra[5].Gravity = .00001f;
        edit.Finish(roster, true);
        if (b.Params.Enabled || b.Params.Chain.Weight != 1.23f || b.BreastProfile.Bra[5].Gravity != .00001f ||
            b.ArmParams.MotionGain != 2.57f || !other.Params.Enabled)
            throw new Exception("delta or identity");
        if (ReferenceEquals(original, b.TestCardData) || original.data.Count != 2 ||
            b.TestCardData.version != 7 || (int)b.TestCardData.data["unknown_key"] != 17)
            throw new Exception("shared card data overwritten");

        b.SaveForTest();
        edit.Begin(a, SomaCardEdits.Body);
        a.Params.Chain.Weight = .3f;
        edit.Finish(roster, false);
        if (b.Params.Chain.Weight != 1.23f) throw new Exception("opt-out ignored");
        var reload = Actor(1, 10);
        reload.TestCardData = b.TestCardData;
        reload.ReloadForTest(false);
        if (reload.Params.Enabled || reload.Params.Chain.Weight != 1.23f)
            throw new Exception("defaults or process memory overrode saved edits");

        b.ArmParams.MotionGain = 1.9f;
        edit.Unify(a, roster);
        if (b.ArmParams.MotionGain != a.ArmParams.MotionGain || b.Params.Chain.Weight != .3f ||
            !other.Params.Enabled || !(bool)b.TestCardData.data["surface_enabled"] ||
            a.TestCardData.data.ContainsKey("surface_enabled"))
            throw new Exception("one-click same-card copy");
        edit.Begin(a, SomaCardEdits.Arm);
        a.ArmParams.MotionGain = 1.68f;
        edit.Finish(roster, true);
        if (b.ArmParams.MotionGain != 1.68f || (float)b.TestCardData.data["arm_mg"] != 1.68f ||
            (int)b.TestCardData.data["unknown_key"] != 17)
            throw new Exception("incremental staging");
    }

    private static void MissingCoordinator()
    {
        StudioOrder.Connect();
        StudioOrder.Prepare();
        var actor = new GameObject("timeline").AddComponent<ChaControl>();
        if (!StudioOrder.Timeline(actor, true) || StudioOrder.Timeline(actor, false))
            throw new Exception("Timeline fallback changed without a coordinator");
    }
}
