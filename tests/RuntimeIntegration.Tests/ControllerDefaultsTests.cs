using System;
using System.IO;
using ExtensibleSaveFormat;
using ThighPhysicsController;
using UnityEngine;

internal static class ControllerDefaultsTests
{
    internal static void Run(Action<string, Action> run)
    {
        run("male card defaults override force-enable and global defaults", MaleCardDefaults);
        run("male defaults skip native takeover and delayed reapply", NoMaleNativeTakeover);
        run("female defaults retain their configured behavior", FemaleDefaults);
        run("male default-off can be opted out", MaleOptOut);
        run("male manual enable survives an outfit reload", ManualEnableSurvivesOutfit);
        run("fresh male card reload reapplies male default-off", FreshMaleReload);
        run("global enable defaults keep male parts off", GlobalDefaults);
        run("new male defaults do not disable a manually enabled namesake", MemoryIsolation);
        run("automatic preset cannot enable male parts", AutomaticPreset);
        run("enabling male default-off restores an active native bridge", EnablePolicyNow);
        run("male setting update leaves loaded female choices alone", LoadedFemaleUnaffected);
        run("isolated male load still remembers edited tuning", IsolatedTuningRemembered);
        run("v5 XML and card preserve advanced values across outfit slots", PresetRoundTrip);
        run("v4 XML restores mapped controls and locale decimals", LegacyPreset);
        run("native refresh coalesces with full apply", NativeRefreshCoalescing);
        run("legacy fields survive save and do not override body defaults", LegacyFields);
    }

    private static void Reset()
    {
        ThighPhysicsControllerPlugin.MemoryProfiles.Clear();
        ThighPhysicsControllerPlugin.Controllers.Clear();
        ThighPhysicsControllerPlugin.AutoApply.Value = true;
        ThighPhysicsControllerPlugin.ForceEnable.Value = true;
        ThighPhysicsControllerPlugin.RememberPerCharacter.Value = true;
        ThighPhysicsControllerPlugin.DisableMaleByDefault.Value = true;
        ThighPhysicsControllerPlugin.ApplyDefaultsToAllCharacters.Value = true;
        ThighPhysicsControllerPlugin.DefaultThighEnabled.Value = true;
        ThighPhysicsControllerPlugin.DefaultArmEnabled.Value = true;
        ThighPhysicsControllerPlugin.DefaultBellyEnabled.Value = true;
        ThighPhysicsControllerPlugin.DefaultBreastEnabled.Value = true;
        ThighPhysicsControllerPlugin.DefaultButtEnabled.Value = true;
        ThighPhysicsControllerPlugin.DefaultPreset.Value = "";
        NativeDynamicBoneBridge.Created = 0;
        NativeDynamicBoneBridge.ApplyCalls = 0;
        NativeDynamicBoneBridge.Restores = 0;
    }

    private static ThighController Create(byte sex, bool card = true)
    {
        GameObject root = new GameObject("defaults test");
        ChaControl character = root.AddComponent<ChaControl>();
        character.chaFile.parameter.sex = sex;
        character.chaFile.parameter.fullname = "Same name";
        ThighController controller = root.AddComponent<ThighController>();
        controller.ChaControl = character;
        if (card)
        {
            PluginData data = new PluginData();
            ThighParams.CreateDefault().WriteData(data);
            ThighParams.WritePart(data.data, "arm_", ThighParams.CreatePartDefaults(FleshPartId.Arm));
            ThighParams.WritePart(data.data, "belly_", ThighParams.CreatePartDefaults(FleshPartId.Belly));
            NativeBustProfile.Write(data.data, "breast_", new NativeBustProfile());
            NativeBodyParams.WritePart(data.data, "butt_", NativeBodyParams.CreateDefault(FleshPartId.Butt));
            controller.TestCardData = data;
        }
        return controller;
    }

    private static void NativeRefreshCoalescing()
    {
        Reset();
        var character = Create(1);
        character.ReloadForTest(false);
        for (int i=0; i<35; ++i) character.UpdateTick();
        int calls = NativeDynamicBoneBridge.ApplyCalls;
        character.ClearDeformation();
        character.RequestNativeReapply(2);
        character.UpdateTick();
        Assert(NativeDynamicBoneBridge.ApplyCalls == calls, "delayed apply executed early");
        character.UpdateTick();
        Assert(NativeDynamicBoneBridge.ApplyCalls == calls+2, "full and native timers committed the body twice");
        character.RequestNativeReapply(1);
        character.UpdateTick();
        Assert(NativeDynamicBoneBridge.ApplyCalls == calls+4, "independent native refresh lost");
    }

    private static void LegacyFields()
    {
        Reset();
        ThighPhysicsControllerPlugin.RememberPerCharacter.Value = false;
        ThighPhysicsControllerPlugin.ApplyDefaultsToAllCharacters.Value = false;
        ThighPhysicsControllerPlugin.DefaultThighEnabled.Value = false;
        var character = Create(1, false);
        var card = new PluginData();
        card.data["surface_enabled"] = true;
        card.data["surface_members"] = 3;
        card.data["surface_strength"] = 0.35f;
        card.data["bp_dynamic_by_clothing"] = false;
        character.TestCardData = card;
        character.ReloadForTest(false);
        Assert(!character.Params.Enabled, "legacy-only card bypassed the configured body defaults");
        character.Params.Chain.Weight = 1.23f;
        character.SaveForTest();
        var saved = character.TestCardData.data;
        Assert((bool)saved["surface_enabled"] && (int)saved["surface_members"] == 3 &&
            (float)saved["surface_strength"] == 0.35f && !(bool)saved["bp_dynamic_by_clothing"],
            "saving body settings modified unrelated card data");
        var copy = Create(1, false);
        copy.TestCardData = character.TestCardData;
        copy.ReloadForTest(false);
        Assert(copy.Params.Chain.Weight == 1.23f, "mixed card dropped body settings");

        var clean = Create(1, false);
        clean.ReloadForTest(false);
        clean.SaveForTest();
        foreach (string key in clean.TestCardData.data.Keys)
            Assert(!key.StartsWith("surface_", StringComparison.Ordinal) && key != "bp_dynamic_by_clothing",
                "new card gained a legacy field: " + key);
    }

    private static void AllOff(ThighController controller)
    {
        Assert(!controller.Params.Enabled && !controller.ArmParams.Enabled && !controller.BellyParams.Enabled,
            "male flesh parts were automatically enabled");
        Assert(!controller.ButtParams.Enabled, "male butt takeover was automatically enabled");
        for (int coordinate = 0; coordinate < 7; coordinate++)
            for (int wear = 0; wear < 3; wear++)
                Assert(!controller.BreastProfile.Get(coordinate, wear).Enabled,
                    "male breast takeover remained enabled for coordinate/wear " + coordinate + "/" + wear);
    }

    private static void MaleCardDefaults()
    {
        Reset();
        ThighPhysicsControllerPlugin.ApplyDefaultsToAllCharacters.Value = false;
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        Assert(controller.IsMale, "test sex must match KK male=0");
        AllOff(controller);
        Assert(Math.Abs(controller.ButtParams.Softness - 0.75f) < 0.0001f, "default-off changed saved tuning");
    }

    private static void NoMaleNativeTakeover()
    {
        Reset();
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        for (int frame = 0; frame < 35; frame++) controller.UpdateTick();
        Assert(NativeDynamicBoneBridge.Created == 0 && NativeDynamicBoneBridge.ApplyCalls == 0,
            "disabled male parts still create/apply a native bridge");
    }

    private static void FemaleDefaults()
    {
        Reset();
        ThighPhysicsControllerPlugin.DefaultArmEnabled.Value = false;
        ThighController controller = Create(1);
        controller.ReloadForTest(false);
        Assert(!controller.IsMale, "test sex must match KK female=1");
        Assert(controller.Params.Enabled && !controller.ArmParams.Enabled && controller.BellyParams.Enabled &&
            controller.GetNativeParams(FleshPartId.Breast).Enabled && controller.ButtParams.Enabled,
            "male policy changed female part defaults");
    }

    private static void MaleOptOut()
    {
        Reset();
        ThighPhysicsControllerPlugin.DisableMaleByDefault.Value = false;
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        Assert(controller.Params.Enabled && controller.ArmParams.Enabled && controller.BellyParams.Enabled &&
            controller.GetNativeParams(FleshPartId.Breast).Enabled && controller.ButtParams.Enabled,
            "opting out did not restore the configured defaults");
    }

    private static void ManualEnableSurvivesOutfit()
    {
        Reset();
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        controller.ButtParams.Enabled = true;
        controller.ReloadForTest(true);
        Assert(controller.ButtParams.Enabled, "outfit refresh revoked an explicit male opt-in");
        Assert(!controller.GetNativeParams(FleshPartId.Breast).Enabled, "outfit refresh enabled unrelated breast states");
    }

    private static void FreshMaleReload()
    {
        Reset();
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        controller.ButtParams.Enabled = true;
        controller.ReloadForTest(false);
        AllOff(controller);
    }

    private static void GlobalDefaults()
    {
        Reset();
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        controller.BreastProfile.SetEnabledAll(true);
        controller.ButtParams.Enabled = true;
        controller.ApplyGlobalDefaultPartEnables();
        AllOff(controller);
    }

    private static void MemoryIsolation()
    {
        Reset();
        ThighController first = Create(0);
        first.ReloadForTest(false);
        NativeBodyParams explicitButt = first.ButtParams.Clone();
        explicitButt.Enabled = true;
        explicitButt.Strength = 1.3f;
        first.SetNativeParams(FleshPartId.Butt, explicitButt);
        ThighController second = Create(0);
        second.ReloadForTest(false);
        AllOff(second);
        Assert(first.ButtParams.Enabled, "loading a namesake revoked the first character's manual opt-in");
        Assert(Math.Abs(second.ButtParams.Strength - 1.3f) < 0.0001f, "default-off lost remembered numeric tuning");
    }

    private static void AutomaticPreset()
    {
        Reset();
        string directory = Path.Combine(Path.GetTempPath(), "soma-male-defaults-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string preset = Path.Combine(directory, "Enabled.xml");
        try
        {
            File.WriteAllText(preset, "<XMLParamThigh Version=\"4\"><BreastPart><Enabled>true</Enabled></BreastPart><ButtPart><Enabled>true</Enabled></ButtPart></XMLParamThigh>", new System.Text.UTF8Encoding(false));
            ThighPhysicsControllerPlugin.PresetDirectory.Value = directory;
            ThighPhysicsControllerPlugin.DefaultPreset.Value = "Enabled.xml";
            ThighController controller = Create(0, false);
            controller.ReloadForTest(false);
            AllOff(controller);
        }
        finally
        {
            File.Delete(preset);
            Directory.Delete(directory, false);
            ThighPhysicsControllerPlugin.DefaultPreset.Value = "";
            ThighPhysicsControllerPlugin.PresetDirectory.Value = Path.GetTempPath();
        }
    }

    private static void EnablePolicyNow()
    {
        Reset();
        ThighPhysicsControllerPlugin.DisableMaleByDefault.Value = false;
        ThighController controller = Create(0);
        controller.ReloadForTest(false);
        Assert(NativeDynamicBoneBridge.Created == 1, "native setup did not establish a restore target");
        ThighPhysicsControllerPlugin.DisableMaleByDefault.Value = true;
        Assert(controller.ApplyMaleDefaultOffNow(), "loaded male was not handled when enabling the policy");
        AllOff(controller);
        int previousApplyCalls = NativeDynamicBoneBridge.ApplyCalls;
        for (int frame = 0; frame < 35; frame++) controller.UpdateTick();
        Assert(NativeDynamicBoneBridge.Restores == 1, "native defaults were not restored exactly once");
        Assert(NativeDynamicBoneBridge.Created == 1 && NativeDynamicBoneBridge.ApplyCalls == previousApplyCalls,
            "delayed work re-created takeover after disabling all parts");
    }

    private static void LoadedFemaleUnaffected()
    {
        Reset();
        ThighController controller = Create(1);
        controller.ReloadForTest(false);
        controller.ButtParams.Enabled = false;
        int applyCalls = NativeDynamicBoneBridge.ApplyCalls;
        Assert(!controller.ApplyMaleDefaultOffNow(), "female was handled by the male setting update");
        Assert(controller.GetNativeParams(FleshPartId.Breast).Enabled && !controller.ButtParams.Enabled &&
            NativeDynamicBoneBridge.ApplyCalls == applyCalls, "male setting update changed loaded female choices");
    }

    private static void IsolatedTuningRemembered()
    {
        Reset();
        Create(0).ReloadForTest(false);
        ThighController second = Create(0);
        second.ReloadForTest(false);
        second.ButtParams.Softness = 0.4f;
        ThighController third = Create(0);
        third.ReloadForTest(false);
        AllOff(third);
        Assert(Math.Abs(third.ButtParams.Softness - 0.4f) < 0.0001f, "isolated load detached active tuning from session memory");
    }

    private static void PresetRoundTrip()
    {
        Reset();
        ThighPhysicsControllerPlugin.RememberPerCharacter.Value = false;
        ThighPhysicsControllerPlugin.ApplyDefaultsToAllCharacters.Value = false;
        ThighPhysicsControllerPlugin.ForceEnable.Value = false;
        ThighController source = Create(1);
        source.ArmParams.Enabled = false;
        source.ArmParams.ChainBones.Get(2).RotAmp = 0.43219876f;
        source.BreastProfile.Naked.AdvancedOverride = true;
        source.BreastProfile.Naked.Bone1.Set(false, 0.4132156f, 0.32f, 0.27f, 0.61f);
        source.ButtParams.AdvancedOverride = true;
        source.ButtParams.Bone1.Inert = 0.31415927f;
        source.BreastProfile.Bra[6].Strength = 1.01234567f;
        source.BreastProfile.Tops[3].MotionResponse = 1.481256f;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xml");
        var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            source.SavePreset(path);
            var fromXml = Create(1);
            fromXml.LoadPreset(path);
            AssertTuning(fromXml);
            source.SaveForTest();
            var fromCard = Create(1);
            fromCard.TestCardData = source.TestCardData;
            fromCard.ReloadForTest(false);
            AssertTuning(fromCard);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = originalCulture; File.Delete(path); }
    }

    private static void AssertTuning(ThighController loaded)
    {
        Assert(!loaded.ArmParams.Enabled && loaded.ArmParams.ChainBones.Get(2).RotAmp == 0.43219876f,
            "lost part enable or chain rotation multiplier");
        var breast = loaded.BreastProfile.Naked;
        Assert(breast.AdvancedOverride && !breast.Bone1.IsRotationCalc && breast.Bone1.Damping == 0.4132156f
            && breast.Bone1.Elasticity == 0.32f && breast.Bone1.Stiffness == 0.27f && breast.Bone1.Inert == 0.61f,
            "lost raw breast coefficients");
        Assert(loaded.ButtParams.AdvancedOverride && loaded.ButtParams.Bone1.Inert == 0.31415927f
            && loaded.BreastProfile.Bra[6].Strength == 1.01234567f
            && loaded.BreastProfile.Tops[3].MotionResponse == 1.481256f, "lost native or outfit state");
    }

    private static void LegacyPreset()
    {
        Reset();
        var controller = Create(1);
        controller.Params.Enabled = false;
        var breast = controller.GetNativeParams(FleshPartId.Breast);
        breast.AdvancedOverride = true;
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            File.WriteAllText(path, "<XMLParamThigh Version='4'><MotionGain>2,125</MotionGain><ChainBoneAmps>" +
                "<Bone Type='Thigh02' Amp='0,725'/></ChainBoneAmps><BreastPart><Strength>0,88</Strength>" +
                "</BreastPart></XMLParamThigh>", System.Text.Encoding.UTF8);
            controller.LoadPreset(path);
            Assert(!breast.AdvancedOverride && breast.Strength == 0.88f, "legacy native preset masked by raw override");
            Assert(!controller.Params.Enabled && controller.Params.MotionGain == 2.125f &&
                controller.Params.ChainBones.Get(1).Amp == 0.725f, "legacy decimal or missing switch mishandled");
        }
        finally { File.Delete(path); }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
