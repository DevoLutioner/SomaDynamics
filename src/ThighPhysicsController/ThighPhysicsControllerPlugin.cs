using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using KKAPI.Chara;
using KKAPI.Studio;
using KKAPI.Studio.SaveLoad;
using Studio;
using UnityEngine;
using static ThighPhysicsController.SomaPanelUnits;

namespace ThighPhysicsController;

[BepInDependency("marco.kkapi")]
[BepInPlugin("codex.koikatumanager.thighphysicscontroller", "Soma Dynamics", "2.3.0.19")]
[DefaultExecutionOrder(-1000)]
public partial class ThighPhysicsControllerPlugin : BaseUnityPlugin
{
    internal static ConfigEntry<KeyboardShortcut> WindowKey;
    internal static ConfigEntry<bool> AutoApply;
    internal static ConfigEntry<bool> ForceEnable;
    internal static ConfigEntry<bool> RememberPerCharacter;
    internal static ConfigEntry<bool> AutoFixSpringDrift;
    internal static ConfigEntry<bool> AutoResetPoseOnStudioChange;
    internal static ConfigEntry<bool> TimelinePlaybackSpringFallback;
    internal static ConfigEntry<bool> TimelineSpringFallbackAuto;
    internal static ConfigEntry<KeyboardShortcut> TimelineSpringFallbackKey;
    internal static ConfigEntry<string> DefaultPreset;
    internal static ConfigEntry<bool> DefaultThighEnabled;
    internal static ConfigEntry<bool> DefaultArmEnabled;
    internal static ConfigEntry<bool> DefaultBellyEnabled;
    internal static ConfigEntry<bool> DefaultBreastEnabled;
    internal static ConfigEntry<bool> DefaultButtEnabled;
    internal static ConfigEntry<bool> DisableMaleByDefault;
    internal static ConfigEntry<bool> ApplyDefaultsToAllCharacters;
    internal static ConfigEntry<bool> DebugCollectMetrics;
    internal static ConfigEntry<bool> DebugGlobalTiming;
    internal static ConfigEntry<bool> DebugLogFlesh;
    internal static ConfigEntry<bool> DebugDumpSkeleton;
    internal static ConfigEntry<string> PresetDirectory;

    internal static readonly List<ThighController> Controllers = new List<ThighController>();
    internal static readonly Dictionary<string, FleshProfile> MemoryProfiles =
        new Dictionary<string, FleshProfile>();

    private bool _showWindow;
    private static volatile bool _maleDefaultsApplyPending;
    private readonly SomaCardSelection _selection = new SomaCardSelection();
    private readonly SomaCardEdits _cardEdits = new SomaCardEdits();
    private bool _linkCopies = true;
    private int _selectedPart;
    private int _presetIndex;
    private string[] _presetFiles = new string[0];
    private string _listedPresetDirectory;
    private float _nextPresetScan;
    private string _presetName = "我的预设.xml";
    private bool _advancedMode;
    private int _page, _toolPage;
    private bool _characterMenu;
    private Vector2 _characterScroll;
    private string _rowTip;
    private string _presetFeedback;
    private float _feedbackUntil;
    private readonly NativeBoneParams _nativePreview = new NativeBoneParams();
    private readonly ThighParams _softnessPreview = ThighParams.CreateDefault();
    private static readonly string[] PartNames = { "大腿", "手臂", "腹部", "胸部", "臀部" };
    private static readonly string[] Pages = { "常用调节", "高级调节", "设置与文件" };
    private static readonly string[] ToolPages = { "全身联调", "默认值", "时间轴", "预设文件" };
    private static readonly string[][] BoneLabels = { new[] { "大腿上段", "大腿中段", "大腿下段", "小腿" },
        new[] { "手臂上段", "手臂中段", "手臂下段" }, new[] { "腰腹" } };
    private static readonly string[] BreastBones = { "cf_j_bust01", "cf_j_bust02", "cf_j_bust03" };
    private static readonly string[] ButtBones = { "cf_d_siri01", "cf_j_siri_01" };
    private Vector2 _scroll = Vector2.zero;

    private readonly Dictionary<string, string> _editBuffers = new Dictionary<string, string>();
    private readonly Dictionary<string, float> _lastValues = new Dictionary<string, float>();

    private static bool _blockInput;
    private static bool _blockScroll;
    private static bool _inputCaptured;
    private static bool _bypassInput;
    private static bool _mouseOverWindow;
    private static Vector2 _lastGuiMouse;
    private static bool _hasGuiMouse;
    private static ManualLogSource _runtimeLog;
    private static bool _loggedBustSoftGuard;
    private static bool _loggedBustGravityGuard;
    private static bool _loggedPushupBridge;
    private static bool _hSceneActive;
    private bool _runtimeTickLogged;

    private Harmony _harmony;
    private Harmony _inputHarmony;
    private bool _pushupBridgeInstalled;

    private void Awake()
    {
        _panelWidth = Config.Bind("Panel", "Width", SomaPanelScale.DefaultWidth, "Window width at the saved reference scale.");
        _panelHeight = Config.Bind("Panel", "Height", 0, "Window height at the saved reference scale. Zero fits the selected tab.");
        _panelScalePercent = Config.Bind("Panel", "ScalePercent", 0, "界面缩放百分比。0 随分辨率自动调整，手动范围 100 到 300。");
        _sizeReferencePercent = Config.Bind("Panel", "SizeReferencePercent", 0, "Scale at which the stored window dimensions were measured. Zero imports legacy pixel sizes.");
        WindowKey = Config.Bind("General", "Window key",
            new KeyboardShortcut(KeyCode.Insert),
            "Toggle the flesh physics window.");
        AutoApply = Config.Bind("General", "Auto apply on load", true,
            "Create and apply thigh dynamic bones on every character load.");
        ForceEnable = Config.Bind("General", "Force enable", true,
            "Re-enable flesh physics even when the card disabled it.");
        RememberPerCharacter = Config.Bind("General", "Remember per-character settings", true,
            "Remember per-character tuning. Studio matches the card's appearance and parameter blocks, excluding outfits.");
        AutoFixSpringDrift = Config.Bind("General", "Auto fix spring drift", true,
            "Slowly ease spring-mode base drift back to the card pose so dancing " +
            "does not progressively deform non-leg parts. Legs follow the live pose.");
        AutoResetPoseOnStudioChange = Config.Bind("General",
            "Auto reset pose on Studio character or animation change", true,
            "Remove Soma's own deformation before Studio changes a character or animation, " +
            "and clear leg inertia on abrupt joint direction changes. Leg protection stays active.");
        TimelinePlaybackSpringFallback = Config.Bind("General",
            "Timeline playback uses Spring fallback", false,
            "When enabled, Chain parts temporarily use the safer Spring solver only while " +
            "Timeline is playing. The saved solver selection is restored on pause or stop.");
        TimelineSpringFallbackAuto = Config.Bind("General",
            "Timeline spring fallback auto detect", false,
            "When the fallback is enabled, apply it only to characters actually driven by " +
            "Timeline (NodesConstraints) instead of every character while Timeline plays.");
        TimelineSpringFallbackKey = Config.Bind("General",
            "Timeline spring fallback hotkey",
            new KeyboardShortcut(),
            "Toggle the Timeline spring fallback during play. Empty means no hotkey.");
        DefaultPreset = Config.Bind("Presets", "Default preset", "",
            "XML preset file name applied automatically to characters that have no saved " +
            "Soma card data (empty = none). Set it from the profile panel.");
        DefaultThighEnabled = Config.Bind("Defaults", "Default thigh enabled", true,
            "Default enable state for the thigh part on newly loaded characters.");
        DefaultArmEnabled = Config.Bind("Defaults", "Default arm enabled", true,
            "Default enable state for the arm part on newly loaded characters.");
        DefaultBellyEnabled = Config.Bind("Defaults", "Default belly enabled", true,
            "Default enable state for the belly part on newly loaded characters.");
        DefaultBreastEnabled = Config.Bind("Defaults", "Default breast enabled", true,
            "Default enable state for the breast native chain on newly loaded characters.");
        DefaultButtEnabled = Config.Bind("Defaults", "Default butt enabled", true,
            "Default enable state for the butt native chain on newly loaded characters.");
        DisableMaleByDefault = Config.Bind("Defaults", "Disable male characters by default", true,
            "Disable all Soma parts when male characters load, overriding saved enable flags " +
            "and Force enable. Individual parts may still be enabled manually; outfit refreshes " +
            "preserve that choice. Turning this off restores the usual defaults on future loads.");
        DisableMaleByDefault.SettingChanged += OnMaleDefaultChanged;
        ApplyDefaultsToAllCharacters = Config.Bind("Defaults",
            "Apply defaults to all characters", false,
            "When enabled, the default part switches above apply to every loaded character " +
            "and override card-saved enable states.");
        DebugCollectMetrics = Config.Bind("Debug", "Collect runtime metrics", false,
            "Log five-second FPC_METRIC windows with mean/RMS/peak offsets and safety reset counts.");
        DebugGlobalTiming = Config.Bind("Debug", "Profile Studio LateUpdate", false,
            "Instrument Studio and plugin LateUpdate methods for troubleshooting. Requires a Studio restart.");
        DebugLogFlesh = Config.Bind("Debug", "Log flesh physics", false,
            "Log flesh physics bone offsets every two seconds.");
        DebugDumpSkeleton = Config.Bind("Debug", "Dump skeleton bones", false,
            "Log all leg/hip/body deformation bone names once per character.");
        PresetDirectory = Config.Bind("Presets", "Preset directory",
            Path.Combine(Path.GetDirectoryName(typeof(ThighPhysicsControllerPlugin).Assembly.Location), "Presets"),
            "Folder for flesh physics XML presets.");
        Directory.CreateDirectory(PresetDirectory.Value);

        CharacterApi.RegisterExtraBehaviour<ThighController>("codex.koikatumanager.thighphysicscontroller");
        _runtimeLog = Logger;
        Logger.LogInfo("Soma Dynamics initialized (autoApply=" + AutoApply.Value +
                       ", forceEnable=" + ForceEnable.Value +
                       ", disableMales=" + DisableMaleByDefault.Value +
                       ", collectMetrics=" + DebugCollectMetrics.Value +
                       ", timelineSpringFallback=" + TimelinePlaybackSpringFallback.Value +
                       ", timelineAuto=" + TimelineSpringFallbackAuto.Value +
                       ", defaultPreset=" + (string.IsNullOrEmpty(DefaultPreset.Value)
                           ? "(none)" : DefaultPreset.Value) +
                       ", presets=" + PresetDirectory.Value + ").");

        try
        {
            // The BPC-compatible guards below use Harmony attributes. They must be
            // registered separately from the manually patched Unity input methods.
            // Without this call, BustSoft/BustGravity can overwrite FPC's values
            // after a body/collision refresh even though the patch classes compile.
            _harmony = new Harmony("codex.koikatumanager.thighphysicscontroller.runtime");
            _harmony.PatchAll(Assembly.GetExecutingAssembly());
            StudioSaveLoadApi.SceneLoad += OnStudioSceneLoad;
            Logger.LogInfo("Native breast and Studio pose-change patches installed.");
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Failed to install FPC Harmony patches: " + ex);
        }
    }

    // KKABMX can collect a baseline at end-of-frame, after the 30000-order
    // leg solver. Its next IK reload would replay Soma's offset as an edit.
    // Only withdraw the addressed bone's own layer. Do not touch modifiers,
    // rig helper bones, or the per-frame ABMX Apply / Reset paths.
    private void InstallLegBaselineBridge()
    {
        if (_harmony == null) return;
        try
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType("KKABMX.Core.BoneModifier", false)
                         ?? assembly.GetType("KKSABMX.Core.BoneModifier", false);
                if (type == null) continue;
                const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                FieldInfo target = type.GetField("_boneTransform", flags);
                if (target == null || target.FieldType != typeof(Transform)) continue;
                var prefix = new HarmonyMethod(typeof(ThighPhysicsControllerPlugin),
                    nameof(BeforeLegBaseline)) { priority = Priority.First };
                int patched = 0;
                foreach (string name in new[] { "CollectBaseline", "CollectPartialBaseline" })
                {
                    MethodInfo method = type.GetMethod(name, flags, null, Type.EmptyTypes, null);
                    if (method == null || method.ReturnType != typeof(void)) continue;
                    _harmony.Patch(method, prefix: prefix);
                    patched++;
                }
                Logger.LogInfo("Soma leg baseline hooks on " + assembly.GetName().Name + ": " + patched);
                return;
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Optional ABMX leg baseline hook unavailable: " + ex.Message);
        }
    }

    // Harmony field injection: three prefix underscores + "_boneTransform".
    private static void BeforeLegBaseline(Transform ____boneTransform)
    {
        if (ReferenceEquals(____boneTransform, null)) return;
        for (int i = 0; i < Controllers.Count; i++)
        {
            var controller = Controllers[i];
            if (controller && controller.ReleaseLegForBaseline(____boneTransform)) return;
        }
    }

    private void Start()
    {
        StudioOrder.Connect();
        InstallPushupCompatibilityBridge();
        InstallLegBaselineBridge();
        if (_harmony != null)
        {
            try
            {
                if (NativeDynamicBoneBridge.InstallNativePriority(_harmony))
                    Logger.LogInfo("Soma native body priority enabled. MMD smoothing yields on managed chains.");
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Optional MMD priority bridge unavailable: " + ex.Message);
            }
        }
    }

    private void InstallPushupCompatibilityBridge()
    {
        if (_pushupBridgeInstalled || _harmony == null)
            return;
        Type pushupController = AccessTools.TypeByName("KK_Plugins.Pushup+PushupController") ??
                                AccessTools.TypeByName("KKS_Plugins.Pushup+PushupController");
        if (pushupController == null)
            return;
        MethodInfo mapped = AccessTools.Method(pushupController, "MapBodyInfoToChaFile");
        MethodInfo prefix = AccessTools.Method(typeof(ThighPhysicsControllerPlugin),
            nameof(PushupMapBodyPrefix));
        MethodInfo postfix = AccessTools.Method(typeof(ThighPhysicsControllerPlugin),
            nameof(PushupMapBodyPostfix));
        if (mapped == null || prefix == null || postfix == null)
        {
            Logger.LogWarning("PushUp detected, but its completed body-map method was not found.");
            return;
        }
        _harmony.Patch(mapped, prefix: new HarmonyMethod(prefix),
            postfix: new HarmonyMethod(postfix));
        _pushupBridgeInstalled = true;
        Logger.LogInfo("PushUp deferred body-shape compatibility bridge installed.");
    }

    private static void PushupMapBodyPrefix(object __instance)
    {
        Component component = __instance as Component;
        if (component == null)
            return;
        ThighController controller = component.GetComponent<ThighController>();
        if (controller != null)
            controller.OnPushupBodyMappingStarted();
    }

    private static void PushupMapBodyPostfix(object __instance)
    {
        Component component = __instance as Component;
        if (component == null)
            return;
        ThighController controller = component.GetComponent<ThighController>();
        if (controller == null)
            return;
        controller.OnPushupBodyMapped();
        if (!_loggedPushupBridge)
        {
            _loggedPushupBridge = true;
            _runtimeLog?.LogInfo("FPC_PUSHUP_COMMIT queued deferred breast/body rebase.");
        }
    }

    private void PatchInputMethod(string methodName, Type parameterType)
    {
        MethodInfo method = AccessTools.Method(typeof(Input), methodName, new[] { parameterType }, null);
        if (method == null)
        {
            return;
        }
        MethodInfo prefix = methodName.StartsWith("GetMouse")
            ? typeof(ThighPhysicsControllerPlugin).GetMethod("MouseButtonPrefix",
                BindingFlags.Static | BindingFlags.NonPublic)
            : typeof(ThighPhysicsControllerPlugin).GetMethod("AxisPrefix",
                BindingFlags.Static | BindingFlags.NonPublic);
        if (prefix != null)
        {
            _inputHarmony.Patch(method, new HarmonyMethod(prefix));
        }
    }

    private void SetInputPatches(bool enabled)
    {
        if (enabled)
        {
            if (_inputHarmony != null)
                return;
            _inputHarmony = new Harmony("codex.koikatumanager.thighphysicscontroller.input");
            PatchInputMethod("GetAxis", typeof(string));
            PatchInputMethod("GetAxisRaw", typeof(string));
            PatchInputMethod("GetMouseButton", typeof(int));
            PatchInputMethod("GetMouseButtonDown", typeof(int));
            PatchInputMethod("GetMouseButtonUp", typeof(int));
            return;
        }
        if (_inputHarmony == null)
            return;
        _inputHarmony.UnpatchSelf();
        _inputHarmony = null;
    }

    private static bool AxisPrefix(string axisName, ref float __result)
    {
        if (_bypassInput)
        {
            return true;
        }
        if (_blockScroll && axisName == "Mouse ScrollWheel")
        {
            __result = 0f;
            return false;
        }
        if ((_blockInput || _mouseOverWindow) && (axisName == "Mouse X" || axisName == "Mouse Y"))
        {
            __result = 0f;
            return false;
        }
        return true;
    }

    private static bool MouseButtonPrefix(ref bool __result)
    {
        if (_bypassInput)
        {
            return true;
        }
        if (_blockInput || _mouseOverWindow)
        {
            __result = false;
            return false;
        }
        return true;
    }

    private void Update()
    {
        if (_maleDefaultsApplyPending)
        {
            _maleDefaultsApplyPending = false;
            if (DisableMaleByDefault.Value)
            {
                int changed = 0;
                for (int i = Controllers.Count - 1; i >= 0; i--)
                {
                    ThighController controller = Controllers[i];
                    if (controller != null && controller.ApplyMaleDefaultOffNow())
                        changed++;
                }
                LogRuntime("SOMA_MALE_DEFAULT action=setting_changed controllers=" + changed);
            }
        }
        if (!_runtimeTickLogged)
        {
            _runtimeTickLogged = true;
            Logger.LogInfo("SOMA_RUNTIME_TICK controllers=" + Controllers.Count +
                           " collectMetrics=" + DebugCollectMetrics.Value);
        }
        KeyboardShortcut shortcut = WindowKey.Value;
        if (shortcut.IsDown())
        {
            _showWindow = !_showWindow;
            SetInputPatches(_showWindow);
        }
        KeyboardShortcut timelineKey = TimelineSpringFallbackKey.Value;
        if (timelineKey.IsDown())
        {
            TimelinePlaybackSpringFallback.Value = !TimelinePlaybackSpringFallback.Value;
            Logger.LogInfo("SOMA_TIMELINE_SAFE hotkey: fallback=" +
                           (TimelinePlaybackSpringFallback.Value ? "enabled" : "disabled") +
                           ", auto=" + TimelineSpringFallbackAuto.Value);
        }
        if (_showWindow)
        {
            Vector2 mouse = _hasGuiMouse
                ? _lastGuiMouse
                : new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            _mouseOverWindow = _windowRect.Contains(mouse);

            _bypassInput = true;
            bool anyMouse = Input.GetMouseButton(0) || Input.GetMouseButton(1) ||
                            Input.GetMouseButton(2);
            _bypassInput = false;
            if (!_inputCaptured && _mouseOverWindow && anyMouse)
                _inputCaptured = true;
            if (_inputCaptured && !anyMouse)
                _inputCaptured = false;
            _blockInput = _inputCaptured || _resizeControl != 0;
            _blockScroll = _mouseOverWindow;
        }
        else
        {
            _inputCaptured = false;
            _mouseOverWindow = false;
            _blockInput = false;
            _blockScroll = false;
        }

        for (int i = Controllers.Count - 1; i >= 0; i--)
        {
            ThighController controller = Controllers[i];
            if (controller != null)
            {
                controller.UpdateTick();
            }
        }

        // Free-H detection: while an H scene is active, every thigh/arm/belly
        // part runs the Spring solver (the H animation owns the limb pose).
        // Chain parts are switched back automatically when the H scene ends.
        bool hSceneActive = HSceneBridge.IsFreeHActive();
        if (hSceneActive != _hSceneActive)
        {
            _hSceneActive = hSceneActive;
            Logger.LogInfo("SOMA_H_MODE hScene=" + hSceneActive);
            if (!hSceneActive)
            {
                for (int i = Controllers.Count - 1; i >= 0; i--)
                {
                    ThighController controller = Controllers[i];
                    if (controller != null)
                    {
                        controller.RestoreHChainModes();
                    }
                }
            }
        }
        if (hSceneActive)
        {
            for (int i = Controllers.Count - 1; i >= 0; i--)
            {
                ThighController controller = Controllers[i];
                if (controller != null)
                {
                    controller.ForceSpringInHScene();
                }
            }
        }
    }

    internal static void LogRuntime(string message)
    {
        _runtimeLog?.LogInfo(message);
    }

    private static void OnMaleDefaultChanged(object sender, EventArgs args)
    {
        // Config reloads need not originate on Unity's main thread. Defer
        // component/Transform changes to Update; disabling the policy is a no-op.
        _maleDefaultsApplyPending = DisableMaleByDefault.Value;
    }

    private void OnDestroy()
    {
        ReleasePanelStyles();
        if (DisableMaleByDefault != null)
            DisableMaleByDefault.SettingChanged -= OnMaleDefaultChanged;
        _maleDefaultsApplyPending = false;
        StudioSaveLoadApi.SceneLoad -= OnStudioSceneLoad;
        SetInputPatches(false);
        if (_harmony != null)
        {
            _harmony.UnpatchSelf();
            _harmony = null;
        }
        _runtimeLog = null;
    }

    private static ThighController FindController(ChaControl chaControl)
    {
        if (chaControl == null)
            return null;
        for (int i = Controllers.Count - 1; i >= 0; i--)
        {
            ThighController controller = Controllers[i];
            if (controller != null && controller.ChaControlMatches(chaControl))
                return controller;
        }
        return null;
    }

    private static void PrepareForStudioPoseChange(OCIChar character)
    {
        if (character == null) return;
        ThighController controller = FindController(character.charInfo);
        if (controller == null) return;
        if (AutoResetPoseOnStudioChange.Value)
            controller.PrepareForStudioPoseChange(2);
    }

    private static void OnStudioSceneLoad(object sender, SceneLoadEventArgs args)
    {
        if (!AutoResetPoseOnStudioChange.Value)
            return;
        int prepared = 0;
        for (int i = Controllers.Count - 1; i >= 0; i--)
        {
            ThighController controller = Controllers[i];
            if (controller == null)
                continue;
            controller.PrepareForStudioPoseChange(2);
            prepared++;
        }
        _runtimeLog?.LogInfo("SOMA_SCENE_REBASE operation=" + args.Operation +
            " controllers=" + prepared);
    }

    [HarmonyPatch(typeof(OCIChar), "LoadAnime")]
    private static class StudioLoadAnimePatch
    {
        [HarmonyPrefix]
        private static void Prefix(OCIChar __instance)
        {
            PrepareForStudioPoseChange(__instance);
        }
    }

    [HarmonyPatch(typeof(OCIChar), "RestartAnime")]
    private static class StudioRestartAnimePatch
    {
        [HarmonyPrefix]
        private static void Prefix(OCIChar __instance)
        {
            PrepareForStudioPoseChange(__instance);
        }
    }

    [HarmonyPatch(typeof(OCIChar), "ChangeChara")]
    private static class StudioChangeCharaPatch
    {
        [HarmonyPrefix]
        private static void Prefix(OCIChar __instance)
        {
            PrepareForStudioPoseChange(__instance);
        }
    }

    private void OnGUI()
    {
        if (!_showWindow)
        {
            if (_resizeControl != 0) FinishPanelResize();
            return;
        }
        Matrix4x4 previousMatrix = GUI.matrix;
        GUISkin previousSkin = GUI.skin;
        Color previousTint = GUI.color, previousContent = GUI.contentColor, previousBackground = GUI.backgroundColor;
        try
        {
            if (Event.current.type == EventType.Layout || !_panelMeasured) UpdatePanelGeometry();
            if (!_panelMeasured) return;
            GUI.color = GUI.contentColor = GUI.backgroundColor = Color.white;
            GUI.matrix = Matrix4x4.identity;
            if (_windowStyle == null) PreparePanelStyles();
            GUI.skin = _panelSkin;
            HandlePanelResize();
            _windowRect = GUI.Window(GetWindowId(), _windowRect, WindowFunction, "", _windowStyle);
            if (Event.current != null)
            {
                _lastGuiMouse = Event.current.mousePosition;
                _hasGuiMouse = true;
            }
            if (Event.current != null && Event.current.type == EventType.Repaint)
            {
                _mouseOverWindow = _showWindow && _windowRect.Contains(_lastGuiMouse);
                _blockScroll = _mouseOverWindow;
            }
        }
        finally
        {
            GUI.skin = previousSkin;
            GUI.matrix = previousMatrix;
            GUI.color = previousTint;
            GUI.contentColor = previousContent;
            GUI.backgroundColor = previousBackground;
        }

    }

    private void UpdatePanelGeometry()
    {
        int width = Screen.width, height = Screen.height;
        if (width <= 0 || height <= 0) return;
        int setting = _panelScalePercent.Value;
        _scaleLimit = SomaPanelScale.Limit(width, height);
        int percent = SomaPanelScale.Resolve(width, height, setting);
        if (!_panelMeasured || percent != _zoom || _autoZoom != (setting == 0))
        {
            if (_resizeControl != 0) FinishPanelResize();
            if (_zoom != percent)
            {
                _scroll *= (float)percent / _zoom;
                ReleasePanelStyles();
            }
            _zoom = SomaPanelUnits.Percent = percent;
            _autoZoom = setting == 0;
            _panelMeasured = true;
            _zoomButton.text = (_autoZoom ? "自动 " : "缩放 ") + percent + "%";
        }
        _viewWidth = width;
        _viewHeight = height;
        if (_resizeControl == 0)
        {
            int reference = _sizeReferencePercent.Value;
            // A legacy user may already have enlarged the window in pixels on a UHD monitor.
            // Keep those stored values intact. A new resize saves logical dimensions at 100%.
            if (reference < 100 || reference > SomaPanelScale.MaxPercent)
            {
                reference = _panelHeight.Value == 0 ? 100 : SomaPanelScale.Resolve(width, height, 0);
                _sizeReferencePercent.Value = reference;
            }
            int w = SomaPanelScale.LegacySize(_panelWidth.Value, SomaPanelScale.MinWidth, reference);
            int h = SomaPanelScale.LegacySize(_panelHeight.Value, SomaPanelScale.MinHeight, reference);
            if (h == 0) h = _page == 0 ? SomaPanelScale.DefaultHeight : 736;
            else if (reference > 100) h = Math.Max(h, SomaPanelScale.DefaultHeight);
            _windowRect.width = ClampPanelSize(Px(w), Px(SomaPanelScale.MinWidth), _viewWidth);
            _windowRect.height = ClampPanelSize(Px(h), Px(SomaPanelScale.MinHeight), _viewHeight);
        }
        _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, _viewWidth - _windowRect.width));
        _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, _viewHeight - _windowRect.height));
    }

    private static int GetWindowId()
    {
        return Mathf.Abs("ThighPhysicsController".GetHashCode()) % 900000;
    }

    private void NoteHover(Rect bounds, string tip)
    {
        if (Event.current.type == EventType.Repaint && bounds.Contains(Event.current.mousePosition))
            _rowTip = tip;
    }

    private void DrawPanelHelp()
    {
        if (Event.current.type != EventType.Repaint) return;
        float top = _windowRect.height - Px(54);
        GUI.DrawTexture(new Rect(Px(12), top, _windowRect.width - Px(24), Px(1)), _trackBase);
        string tip = null;
        if (new Rect(0f, 0f, _windowRect.width, _windowRect.height).Contains(Event.current.mousePosition))
            tip = !string.IsNullOrEmpty(_rowTip) ? _rowTip : GUI.tooltip;
        GUI.Label(new Rect(Px(12), top + Px(1), _windowRect.width - Px(126), Px(51)),
            string.IsNullOrEmpty(tip) ? "悬停查看说明和单位，点击顶部百分比恢复自动缩放。" : tip, _footer);
    }

    private int PanelTabs(int selected, string[] names)
    {
        GUILayout.BeginHorizontal();
        for (int i = 0; i < names.Length; i++)
            if (GUILayout.Button(SomaPanelText.Label(names[i]), i == selected ? _activeNav : _nav, GUILayout.ExpandWidth(true)))
                selected = i;
        GUILayout.EndHorizontal();
        return selected;
    }

    private void WindowFunction(int windowId)
    {
        _rowTip = null;
        GUILayout.BeginHorizontal();
        DrawPanelTitle("Soma Dynamics");
        if (GUILayout.Button(SomaPanelText.Label("关闭"), _nav, GUILayout.Width(Px(58f))))
        {
            _showWindow = false;
            SetInputPatches(false);
        }
        GUILayout.EndHorizontal();
        int page = PanelTabs(_page, Pages);
        if (page != _page) { _page = page; _scroll = Vector2.zero; GUI.FocusControl(""); }
        GUILayout.Space(Px(6f));
        _advancedMode = _page == 1;
        if (Controllers.Count == 0)
        {
            GUILayout.Label("载入角色后即可调节物理。");
        }
        else
        {
            var controller = _selection.Resolve(Controllers);
            int selected = Controllers.IndexOf(controller);
            int copies = StudioAPI.InsideStudio ? SomaCardSelection.Count(Controllers,controller) : 1;
            GUILayout.BeginHorizontal();
            GUILayout.Label("当前角色", _hint, GUILayout.Width(Px(88f)));
            if (Controllers.Count == 1) GUILayout.Label(controller.DisplayName, _sectionHeading);
            else if (GUILayout.Button(new GUIContent((selected+1) + " · " + controller.DisplayName + "  ▾", "展开角色列表，选择要调节的人物。"), _nav)) _characterMenu = !_characterMenu;
            if (copies > 1)
            {
                _linkCopies = GUILayout.Toggle(_linkCopies, new GUIContent("同卡联动 ×" + copies,
                    "仅同步本次修改的物理参数，随场景保存。服装、姿势、道具保持独立。"), GUILayout.Width(Px(144f)));
                if (GUILayout.Button(new GUIContent("统一数值", "把当前角色的身体物理参数一次性应用到同卡副本。"),
                    _nav, GUILayout.Width(Px(104f)))) _cardEdits.Unify(controller,Controllers);
            }
            GUILayout.EndHorizontal();
            if (_characterMenu && Controllers.Count > 1)
            {
                _characterScroll = GUILayout.BeginScrollView(_characterScroll, GUILayout.Height(Px(Mathf.Min(110f, Controllers.Count * 36f))));
                for (int i = 0; i < Controllers.Count; i++)
                    if (GUILayout.Button(new GUIContent((i+1) + " · " + Controllers[i].DisplayName, "编辑这名角色的物理。"), i == selected ? _activeNav : _nav))
                    {
                        _selection.Choose(controller = Controllers[i]);
                        GUI.FocusControl("");
                        _characterMenu = false;
                    }
                GUILayout.EndScrollView();
            }
            _scroll = GUILayout.BeginScrollView(_scroll);
            int scope = PanelEditScope();
            if (scope != 0) _cardEdits.Begin(controller,scope);
            DrawControllerPanel(controller);
            if (scope != 0) _cardEdits.Finish(Controllers,_linkCopies);
            GUILayout.EndScrollView();
            if (Event.current.type == EventType.Repaint &&
                !GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition))
                _rowTip = null;
        }
        DrawPanelHelp();
        DrawResizeGrip();
        GUI.DragWindow(new Rect(0f, 0f, _windowRect.width - Px(270), Px(46)));
    }

    private int PanelEditScope()
    {
        if (!StudioAPI.InsideStudio) return 0;
        var action = Event.current.type;
        if (action != EventType.MouseDown && action != EventType.MouseDrag && action != EventType.MouseUp &&
            action != EventType.KeyDown && action != EventType.KeyUp && action != EventType.ExecuteCommand) return 0;
        if (_page == 2) return (_toolPage == 0 || _toolPage == 3) ? SomaCardEdits.Body : 0;
        if (_page == 0 && action == EventType.MouseUp) return SomaCardEdits.Body;
        return 1 << _selectedPart;
    }

    private void DrawControllerPanel(ThighController controller)
    {
        if (_page == 2)
        {
            _toolPage = PanelTabs(_toolPage, ToolPages);
            if (_toolPage == 0) DrawWholeBodyPanel(controller);
            else if (_toolPage == 1) DrawDefaultsPanel();
            else if (_toolPage == 2) DrawTimelinePanel();
            else DrawProfilePanel(controller);
            return;
        }
        if (!_advancedMode)
        {
            GUILayout.Space(Px(4f));
            GUILayout.BeginHorizontal();
            GUILayout.Label("全身舞蹈预设", GUILayout.Width(Px(108f)));
            if (GUILayout.Button(SomaPanelText.Label("低 · 轻舞"), _nav)) ApplyFeelPreset(controller, FleshFeelPreset.Stable);
            if (GUILayout.Button(SomaPanelText.Label("中 · 律动"), _nav)) ApplyFeelPreset(controller, FleshFeelPreset.Natural);
            if (GUILayout.Button(SomaPanelText.Label("高 · 强拍"), _nav)) ApplyFeelPreset(controller, FleshFeelPreset.Dance);
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(Px(4f));
        string[] partNames = PartNames;
        _selectedPart = PanelTabs(_selectedPart, partNames);
        FleshPartId partId = (FleshPartId)_selectedPart;
        if (partId == FleshPartId.Breast || partId == FleshPartId.Butt)
        {
            DrawNativeBodyPanel(controller, partId, partNames[_selectedPart]);
            return;
        }
        ThighParams part = controller.GetParams(partId);
        string partLabel = partNames[_selectedPart];

        bool oldPartEnabled = part.Enabled;
        bool newPartEnabled = GUILayout.Toggle(part.Enabled,
            new GUIContent("启用" + partLabel + "物理", "开关当前角色此部位的摆动，设置随场景或角色卡保存。"));
        if (newPartEnabled != oldPartEnabled)
        {
            part.Enabled = newPartEnabled;
            controller.Apply(resetPosition: false);
        }


        bool gamePhysics = part.GamePhysics;
        GUILayout.BeginHorizontal();
        GUILayout.Label("求解模式", GUILayout.Width(Px(108f)));
        if (GUILayout.Button(SomaPanelText.Label("弹簧"), !gamePhysics ? _activeNav : _nav) && gamePhysics)
        {
            part.GamePhysics = false;
        }
        if (GUILayout.Button(SomaPanelText.Label("链式"), gamePhysics ? _activeNav : _nav) && !gamePhysics)
        {
            part.GamePhysics = true;
        }
        GUILayout.EndHorizontal();
        if (gamePhysics != part.GamePhysics)
        {
            // Clear the previous mode's deformation first, otherwise the chain
            // captures the deformed pose as its base and never rebounds.
            controller.ClearDeformation();
            controller.Apply(resetPosition: true);
        }

        string ctrlId = "c" + controller.GetInstanceID() + "_p" + _selectedPart;
        if (partId == FleshPartId.Thigh)
        {
            bool automatic = GUILayout.Toggle(AutoResetPoseOnStudioChange.Value,
                SomaPanelText.Label("自动校准姿态（全局）"));
            if (automatic != AutoResetPoseOnStudioChange.Value)
                AutoResetPoseOnStudioChange.Value = automatic;
        }
        if (!_advancedMode)
        {
            GUILayout.Space(Px(6f));
            float strength = FleshTuning.GetStrength(part);
            float newStrength = NumericSlider(ctrlId + "_simple_strength", strength, 0f,
                FleshParameterRanges.TargetMax, "摆动强度");
            if (Mathf.Abs(newStrength - strength) > 0.00001f)
            {
                FleshTuning.SetStrength(part, newStrength);
            }

            bool customSoftness = !FleshTuning.MatchesSoftnessCurve(part, partId, _softnessPreview);
            float softness = FleshTuning.GetSoftness(part, partId);
            float newSoftness = NumericSlider(ctrlId + "_simple_softness", softness, 0f,
                FleshParameterRanges.TargetMax, customSoftness ? "柔顺度＊" : "柔顺度");
            if (Mathf.Abs(newSoftness - softness) > 0.00001f)
            {
                FleshTuning.SetSoftness(part, partId, newSoftness);
            }

            float motionTarget = FleshTuning.GetMotionTarget(part);
            float newMotionTarget = NumericSlider(ctrlId + "_simple_motion", motionTarget,
                0f, FleshParameterRanges.TargetMax, "动作响应");
            if (Mathf.Abs(newMotionTarget - motionTarget) > 0.00001f)
                FleshTuning.SetMotionTarget(part, newMotionTarget);
            if (partId == FleshPartId.Thigh)
            {
                PerBoneAmount calf = (part.GamePhysics ? part.ChainBones : part.Bones).Leg02;
                calf.Amp = NumericSlider(ctrlId + (part.GamePhysics ? "_calf_chain" : "_calf_spring"), calf.Amp,
                    0f, FleshParameterRanges.BoneAmplitudeMax, "小腿幅度", true);
            }
            if (customSoftness) GUILayout.Label("＊逐骨数值已自定义，柔顺度按当前惯性显示。", _hint);
            if (Time.unscaledTime < _feedbackUntil) GUILayout.Label(_presetFeedback);
            GUILayout.Space(Px(6f));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(SomaPanelText.Label(partId == FleshPartId.Thigh ? "校准腿部" : "恢复姿态"), _nav))
            {
                if (partId == FleshPartId.Thigh) controller.CalibrateLegPose();
                else controller.ClearDeformation();
            }
            if (GUILayout.Button(SomaPanelText.Label("重设本部位"), _nav))
            {
                controller.SetParams(partId, ThighParams.CreatePartDefaults(partId));
                controller.ClearDeformation();
                controller.Apply(resetPosition: true);
            }
            GUILayout.EndHorizontal();
            return;
        }

        part.MotionGain = NumericSlider(ctrlId + "_mg", part.MotionGain, 0f,
            FleshParameterRanges.MotionGainMax, "动作增益");
        if (part.GamePhysics)
        {
            GUILayout.Space(Px(6f));
            GUILayout.Label("链式求解", _sectionHeading);
            ChainParams chain = part.Chain;

            chain.Weight = NumericSlider(ctrlId + "_cw", chain.Weight, 0f,
                FleshParameterRanges.WeightMax, "权重");

            chain.Gravity = NumericSlider(ctrlId + "_cg", chain.Gravity,
                -FleshParameterRanges.GravityMax, FleshParameterRanges.GravityMax, "重力偏移");
            chain.Damping = NumericSlider(ctrlId + "_cd", chain.Damping, 0f, 1f, "阻尼");
            chain.Elasticity = NumericSlider(ctrlId + "_ce", chain.Elasticity, 0f, 1f, "弹性");
            chain.Stiffness = NumericSlider(ctrlId + "_cs", chain.Stiffness, 0f, 1f, "刚度");
            chain.Inert = NumericSlider(ctrlId + "_ci", chain.Inert, 0f,
                FleshParameterRanges.CustomInertMax, "惯性");
            chain.JitterFreq = NumericSlider(ctrlId + "_cjf", chain.JitterFreq, 0f,
                FleshParameterRanges.JitterFrequencyMax,
                "回弹速度");
        }
        else
        {

            part.Weight = NumericSlider(ctrlId + "_w", part.Weight, 0f,
                FleshParameterRanges.WeightMax, "权重");

            part.Gravity = NumericSlider(ctrlId + "_g", part.Gravity,
                -FleshParameterRanges.GravityMax, FleshParameterRanges.GravityMax, "重力偏移");
            part.JitterFreq = NumericSlider(ctrlId + "_jf", part.JitterFreq, 0f,
                FleshParameterRanges.JitterFrequencyMax,
                "回弹速度");
            part.MotionSmooth = NumericSlider(ctrlId + "_ms", part.MotionSmooth, 0.05f,
                FleshParameterRanges.MotionSmoothMax,
                "输入跟随");
            DrawBoneSection(ctrlId, partLabel, part.Thigh00);
        }

        GUILayout.Space(Px(6f));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(SomaPanelText.Label(partId == FleshPartId.Thigh ? "校准腿部" : "恢复姿态")))
        {
            if (partId == FleshPartId.Thigh) controller.CalibrateLegPose();
            else controller.ClearDeformation();
        }
        if (GUILayout.Button(SomaPanelText.Label("重设本部位")))
        {
            controller.SetParams(partId, ThighParams.CreatePartDefaults(partId));
            controller.ClearDeformation();
            controller.Apply(resetPosition: true);
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(Px(6f));
        DrawBoneAmounts(ctrlId, part.GamePhysics ? part.ChainBones : part.Bones,
            part.GamePhysics, BoneLabels[_selectedPart]);
    }

    private GUILayoutOption HintWidth()
    {
        return GUILayout.Width(Mathf.Max(1f, _windowRect.width - _windowStyle.padding.horizontal - Px(24)));
    }

    private void DrawProfilePanel(ThighController controller)
    {
        GUILayout.Label("角色物理预设", _sectionHeading);
        GUILayout.Label("XML 文件包含当前角色的大腿、手臂、腹部、胸部和臀部参数。", _hint, HintWidth());
        string[] presetFiles = GetPresetFiles();
        if (presetFiles.Length > 0)
        {
            if (_presetIndex >= presetFiles.Length)
            {
                _presetIndex = 0;
            }
            _presetIndex = GUILayout.SelectionGrid(_presetIndex, presetFiles, 1);
        }
        else
        {
            GUILayout.Label("预设目录中还没有 XML 文件。");
        }
        GUILayout.BeginHorizontal();
        GUILayout.Label("文件名", GUILayout.Width(Px(60f)));
        _presetName = GUILayout.TextField(_presetName, 120);
        NoteHover(GUILayoutUtility.GetLastRect(), "输入保存名称，扩展名可省略。");
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(SomaPanelText.Label("保存当前")))
        {
            string targetPath = Path.Combine(PresetDirectory.Value, EnsureXml(_presetName));
            controller.SavePreset(targetPath);
            int newIndex = Array.IndexOf(GetPresetFiles(true), EnsureXml(_presetName));
            if (newIndex >= 0)
            {
                _presetIndex = newIndex;
            }
            Logger.LogInfo("FPC_PRESET_APPLY saved preset " + Path.GetFileName(targetPath));
        }
        bool canEdit = GUI.enabled;
        GUI.enabled = canEdit && presetFiles.Length > 0;
        if (GUILayout.Button(SomaPanelText.Label("应用所选")) && presetFiles.Length > 0)
        {
            controller.LoadPreset(Path.Combine(PresetDirectory.Value, presetFiles[_presetIndex]));
            controller.Apply(resetPosition: true);
        }
        GUI.enabled = canEdit;
        if (GUILayout.Button(SomaPanelText.Label("打开文件…")))
        {
            string sourcePath;
            if (WindowsFileDialog.ShowOpen(PresetDirectory.Value, out sourcePath))
            {
                controller.LoadPreset(sourcePath);
                controller.Apply(resetPosition: true);
            }
        }
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUI.enabled = canEdit && presetFiles.Length > 0;
        if (GUILayout.Button(SomaPanelText.Label("设为默认")) && presetFiles.Length > 0)
        {
            DefaultPreset.Value = presetFiles[_presetIndex];
            Logger.LogInfo("FPC_PRESET_APPLY default preset set to " + DefaultPreset.Value);
        }
        GUI.enabled = canEdit && !string.IsNullOrEmpty(DefaultPreset.Value);
        if (GUILayout.Button(SomaPanelText.Label("清除默认")))
        {
            DefaultPreset.Value = "";
            Logger.LogInfo("FPC_PRESET_APPLY default preset cleared");
        }
        GUI.enabled = canEdit;
        if (GUILayout.Button(SomaPanelText.Label("另存为…")))
        {
            string targetPath;
            if (WindowsFileDialog.ShowSave(PresetDirectory.Value, EnsureXml(_presetName), out targetPath))
            {
                controller.SavePreset(targetPath);
            }
        }
        GUILayout.EndHorizontal();
        GUILayout.Label(string.IsNullOrEmpty(DefaultPreset.Value)
            ? "未设置默认预设。没有卡内参数的角色使用内置参数。"
            : "默认预设　" + DefaultPreset.Value + "（无卡数据的角色自动应用）",
            _hint, HintWidth());
    }

    private void DrawTimelinePanel()
    {
        GUILayout.Label("时间轴播放兼容", _sectionHeading);
        int timelineMode = !TimelinePlaybackSpringFallback.Value ? 0
            : TimelineSpringFallbackAuto.Value ? 2 : 1;
        int newTimelineMode = timelineMode;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("关闭", "保留时间轴播放前的求解模式。"), timelineMode == 0 ? _activeNav : _nav) && timelineMode != 0)
        {
            newTimelineMode = 0;
        }
        if (GUILayout.Button(SomaPanelText.Label("手动"), timelineMode == 1 ? _activeNav : _nav) && timelineMode != 1)
        {
            newTimelineMode = 1;
        }
        if (GUILayout.Button(SomaPanelText.Label("自动"), timelineMode == 2 ? _activeNav : _nav) && timelineMode != 2)
        {
            newTimelineMode = 2;
        }
        GUILayout.EndHorizontal();
        if (newTimelineMode != timelineMode)
        {
            TimelinePlaybackSpringFallback.Value = newTimelineMode != 0;
            TimelineSpringFallbackAuto.Value = newTimelineMode == 2;
            Logger.LogInfo("SOMA_TIMELINE_SAFE option=" +
                           (newTimelineMode == 0 ? "disabled" :
                            newTimelineMode == 1 ? "manual" : "auto"));
        }
        if (newTimelineMode == 0)
        {
            GUILayout.Label("关闭时，时间轴播放沿用角色已选的求解方式。",
                _hint, HintWidth());
        }
        else if (newTimelineMode == 1)
        {
            GUILayout.Label(TimelineConstraintBridge.IsTimelinePlaying()
                ? "播放中，链式部位暂时使用弹簧。停止播放后恢复。"
                : "等待播放。播放时间轴时，链式部位会临时使用弹簧。",
                _hint, HintWidth());
        }
        else
        {
            GUILayout.Label(TimelineConstraintBridge.IsTimelinePlaying()
                ? "播放中。通过节点约束驱动的角色临时使用弹簧。"
                : "等待播放。时间轴通过节点约束驱动角色后自动生效。",
                _hint, HintWidth());
        }
        string timelineHotkey = TimelineSpringFallbackKey.Value.MainKey == KeyCode.None
            ? "未设置（可在 F1 配置）"
            : TimelineSpringFallbackKey.Value.ToString();
        GUILayout.Label("快捷键：" + timelineHotkey, _hint, HintWidth());


    }

    private void DrawDefaultsPanel()
    {
        GUILayout.Label("角色载入默认值", _sectionHeading);
        DrawDefaultToggle(DisableMaleByDefault, "男性角色默认关闭");
        GUILayout.Label("男性载入时各部位默认关闭。手动启用后，换装会保留选择。", _hint, HintWidth());
        bool defaultsChanged = false;
        defaultsChanged |= DrawDefaultToggle(DefaultThighEnabled, "默认启用大腿");
        defaultsChanged |= DrawDefaultToggle(DefaultArmEnabled, "默认启用手臂");
        defaultsChanged |= DrawDefaultToggle(DefaultBellyEnabled, "默认启用腹部");
        defaultsChanged |= DrawDefaultToggle(DefaultBreastEnabled, "默认启用胸部");
        defaultsChanged |= DrawDefaultToggle(DefaultButtEnabled, "默认启用臀部");
        bool oldApplyAll = ApplyDefaultsToAllCharacters.Value;
        bool newApplyAll = GUILayout.Toggle(oldApplyAll,
            SomaPanelText.Label("覆盖全部角色的部位开关"));
        if (newApplyAll != oldApplyAll)
        {
            ApplyDefaultsToAllCharacters.Value = newApplyAll;
            defaultsChanged = true;
            if (_runtimeLog != null)
            {
                _runtimeLog.LogInfo("FPC_DEFAULTS_APPLY applyToAll=" + newApplyAll);
            }
        }
        if (defaultsChanged && ApplyDefaultsToAllCharacters.Value)
        {
            // 应用到所有角色时立即生效:遍历已加载角色当场套用。
            for (int i = Controllers.Count - 1; i >= 0; i--)
            {
                ThighController c = Controllers[i];
                if (c != null)
                {
                    c.ApplyGlobalDefaultPartEnables();
                }
            }
            if (_runtimeLog != null)
            {
                _runtimeLog.LogInfo("FPC_DEFAULTS_APPLY applied to " + Controllers.Count +
                                    " loaded character(s)");
            }
        }
        GUILayout.Label(ApplyDefaultsToAllCharacters.Value
            ? "已载入角色和随后载入的角色都使用这些开关。"
            : "只有新载入且没有卡内参数的角色会使用这些开关。",
            _hint, HintWidth());
    }

    private static bool DrawDefaultToggle(ConfigEntry<bool> entry, string label)
    {
        bool oldValue = entry.Value;
        bool newValue = GUILayout.Toggle(oldValue, SomaPanelText.Label(label));
        if (newValue != oldValue)
        {
            entry.Value = newValue;
            if (_runtimeLog != null)
            {
                _runtimeLog.LogInfo("FPC_DEFAULTS_APPLY " + entry.Definition.Key + "=" + newValue);
            }
            return true;
        }
        return false;
    }

    private void DrawWholeBodyPanel(ThighController controller)
    {
        string ctrlId = "c" + controller.GetInstanceID() + "_whole";
        NativeBodyParams breast = controller.GetNativeParams(FleshPartId.Breast);
        NativeBodyParams butt = controller.GetNativeParams(FleshPartId.Butt);
        float strength = breast.Strength + butt.Strength;
        float softness = breast.Softness + butt.Softness;
        float motion = breast.MotionResponse + butt.MotionResponse;
        for (int i = 0; i < 3; i++)
        {
            FleshPartId part = (FleshPartId)i;
            ThighParams value = controller.GetParams(part);
            strength += FleshTuning.GetStrength(value);
            softness += FleshTuning.GetSoftness(value, part);
            motion += FleshTuning.GetMotionTarget(value);
        }
        strength /= 5f;
        softness /= 5f;
        motion /= 5f;

        GUILayout.Label("全身参数", _sectionHeading);
        GUILayout.Label("数值显示五个部位的平均值。调整某一项会把五个部位的该项设为同值。",
            _hint, HintWidth());
        if (breast.AdvancedOverride || butt.AdvancedOverride)
            GUILayout.Label("胸臀含逐骨覆盖。全身强度或柔顺度会切回推荐映射，动作响应可独立调整。", _hint, HintWidth());
        float newStrength = NumericSlider(ctrlId + "_strength", strength, 0f,
            FleshParameterRanges.TargetMax, "摆动强度");
        float newSoftness = NumericSlider(ctrlId + "_softness", softness, 0f,
            FleshParameterRanges.TargetMax, "柔顺度");
        float newMotion = NumericSlider(ctrlId + "_motion", motion, 0f,
            FleshParameterRanges.TargetMax, "动作响应");
        bool setStrength = Mathf.Abs(newStrength - strength) > 0.00001f;
        bool setSoftness = Mathf.Abs(newSoftness - softness) > 0.00001f;
        bool setMotion = Mathf.Abs(newMotion - motion) > 0.00001f;
        if (setStrength || setSoftness || setMotion)
        {
            controller.SetWholeBodyTargets(newStrength, newSoftness, newMotion,
                setStrength, setSoftness, setMotion);
        }

        GUILayout.Label("大腿、手臂与腹部求解模式", _sectionHeading);
        ThighParams wholeThigh = controller.GetParams(FleshPartId.Thigh);
        ThighParams wholeArm = controller.GetParams(FleshPartId.Arm);
        ThighParams wholeBelly = controller.GetParams(FleshPartId.Belly);
        bool allSpring = !wholeThigh.GamePhysics && !wholeArm.GamePhysics &&
                         !wholeBelly.GamePhysics;
        bool allChain = wholeThigh.GamePhysics && wholeArm.GamePhysics &&
                        wholeBelly.GamePhysics;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(SomaPanelText.Label("全部弹簧"), allSpring ? _activeNav : _nav) && !allSpring)
        {
            SetAllPartsMode(controller, false);
        }
        if (GUILayout.Button(SomaPanelText.Label("全部链式"), allChain ? _activeNav : _nav) && !allChain)
        {
            SetAllPartsMode(controller, true);
        }
        GUILayout.EndHorizontal();
        GUILayout.Label("设置即时生效，随场景或角色卡保存。", _hint);
    }

    private static void SetAllPartsMode(ThighController controller, bool chain)
    {
        bool changed = false;
        for (int i = 0; i < 3; i++)
        {
            ThighParams part = controller.GetParams((FleshPartId)i);
            if (part.GamePhysics != chain)
            {
                part.GamePhysics = chain;
                changed = true;
            }
        }
        if (changed)
        {
            controller.ClearDeformation();
            controller.Apply(resetPosition: true);
        }
    }

    private void DrawNativeBodyPanel(ThighController controller, FleshPartId partId,
        string partLabel)
    {
        NativeBodyParams part = controller.GetNativeParams(partId);
        string ctrlId = "c" + controller.GetInstanceID() + "_p" + _selectedPart;
        if (partId == FleshPartId.Breast) ctrlId += "_" + controller.CurrentBustStateLabel;
        bool oldEnabled = part.Enabled;
        float oldStrength = part.Strength;
        float oldSoftness = part.Softness;
        float oldResponse = part.MotionResponse;
        GUILayout.Space(Px(6f));
        if (_advancedMode) GUILayout.Label("游戏原生碰撞链", _sectionHeading);
        bool newEnabled = GUILayout.Toggle(part.Enabled,
            new GUIContent("启用" + partLabel + "物理", "开关当前角色此部位的摆动，设置随场景或角色卡保存。"));
        if (newEnabled != oldEnabled)
        {
            part.Enabled = newEnabled;
        }
        if (partId == FleshPartId.Breast)
        {
            int state = controller.CurrentBustWearState;
            string wear = state == 2 ? "上衣" : state == 1 ? "内衣" : "无上衣";
            GUILayout.Label("穿着状态　" + wear + "  ·  第 " + (controller.CurrentCoordinateIndex + 1) + " 套",
                _hint, HintWidth());
        }

        GUILayout.Space(Px(6f));
        bool guiEnabled = GUI.enabled;
        if (part.AdvancedOverride)
            GUILayout.Label("逐骨覆盖生效中。动作响应仍可调节。");
        GUI.enabled = guiEnabled && !part.AdvancedOverride;
        part.Strength = NumericSlider(ctrlId + "_native_strength", part.Strength, 0f,
            FleshParameterRanges.TargetMax, "摆动强度");
        part.Softness = NumericSlider(ctrlId + "_native_softness", part.Softness, 0f,
            FleshParameterRanges.TargetMax, "柔顺度");
        GUI.enabled = guiEnabled;
        part.MotionResponse = NumericSlider(ctrlId + "_native_response",
            part.MotionResponse, 0f, FleshParameterRanges.TargetMax, "动作响应");
        if (partId == FleshPartId.Breast && part.Enabled && part.MotionResponse <= 0.00001f &&
            GUILayout.Button(new GUIContent("动作响应为零　恢复本套中档响应",
                "只恢复当前穿着状态的动作响应，保留逐骨设置和其他服装。")))
        {
            part.MotionResponse = NativeBodyTuning.MediumBustResponse(controller.CurrentBustWearState);
        }
        bool simpleChanged = Mathf.Abs(part.Strength - oldStrength) > 0.00001f ||
                             Mathf.Abs(part.Softness - oldSoftness) > 0.00001f ||
                             Mathf.Abs(part.MotionResponse - oldResponse) > 0.00001f;
        if (part.AdvancedOverride && GUILayout.Button(SomaPanelText.Label("使用推荐映射")))
        {
            part.AdvancedOverride = false;
            simpleChanged = true;
        }

        bool advancedChanged = false;
        if (_advancedMode)
        {
            float oldGravity = part.Gravity;

            part.Gravity = NumericSlider(ctrlId + "_native_gravity", part.Gravity,
                -FleshParameterRanges.NativeGravityMax,
                FleshParameterRanges.NativeGravityMax, "原生重力");
            advancedChanged = part.Gravity != oldGravity;
            if (!part.AdvancedOverride && GUILayout.Button(SomaPanelText.Label("编辑生效骨骼值")))
            {
                NativeBodyTuning.BeginOverride(part, partId);
                advancedChanged = true;
            }
            string[] labels = partId == FleshPartId.Breast ? BreastBones : ButtBones;
            GUI.enabled = guiEnabled && part.AdvancedOverride;
            for (int i = 0; i < labels.Length; i++)
            {
                NativeBoneParams bone = part.AdvancedOverride ? part.GetBone(i) : _nativePreview;
                if (!part.AdvancedOverride) NativeBodyTuning.EffectiveBone(part, partId, i).CopyTo(bone);
                advancedChanged |= DrawNativeBoneEditor(ctrlId, i, labels[i], bone);
            }
            GUI.enabled = guiEnabled;
            if (partId == FleshPartId.Breast &&
                GUILayout.Button(SomaPanelText.Label("复制到全部胸部状态")))
            {
                controller.CopyCurrentBreastToAllStates();
            }
        }

        if (!_advancedMode && Time.unscaledTime < _feedbackUntil) GUILayout.Label(_presetFeedback);
        if (oldEnabled != part.Enabled || simpleChanged || advancedChanged)
            controller.RequestNativeReapply(1);

        GUILayout.Space(Px(6f));
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(SomaPanelText.Label("重设本部位")))
        {
            controller.SetNativeParams(partId, NativeBodyParams.CreateDefault(partId));
            controller.Apply(resetPosition: true);
            GUILayout.EndHorizontal();
            return;
        }
        GUILayout.EndHorizontal();
        GUILayout.Label("使用游戏原生碰撞，设置即时生效并随场景或角色卡保存。",
            _hint, HintWidth());
    }

    private bool DrawNativeBoneEditor(string ctrlId, int index, string label,
        NativeBoneParams bone)
    {
        bool changed = false;
        GUILayout.Space(Px(4f));
        GUILayout.Label(new GUIContent((label.Contains("bust") ? "胸部" : "臀部") + "第 " + (index + 1) + " 节", "游戏骨骼　" + label), _sectionHeading);
        bool rotation = GUILayout.Toggle(bone.IsRotationCalc, SomaPanelText.Label("参与旋转计算"));
        if (rotation != bone.IsRotationCalc)
        {
            bone.IsRotationCalc = rotation;
            changed = true;
        }
        float value = NumericSlider(ctrlId + "_nb" + index + "_d", bone.Damping,
            0f, 1f, "阻尼");
        changed |= Mathf.Abs(value - bone.Damping) > 0.00001f;
        bone.Damping = value;
        value = NumericSlider(ctrlId + "_nb" + index + "_e", bone.Elasticity,
            0f, 1f, "弹性");
        changed |= Mathf.Abs(value - bone.Elasticity) > 0.00001f;
        bone.Elasticity = value;
        value = NumericSlider(ctrlId + "_nb" + index + "_s", bone.Stiffness,
            0f, 1f, "刚度");
        changed |= Mathf.Abs(value - bone.Stiffness) > 0.00001f;
        bone.Stiffness = value;
        value = NumericSlider(ctrlId + "_nb" + index + "_i", bone.Inert,
            0f, 1f, "惯性");
        changed |= Mathf.Abs(value - bone.Inert) > 0.00001f;
        bone.Inert = value;
        return changed;
    }

    private void ApplyFeelPreset(ThighController controller, FleshFeelPreset preset)
    {
        for (int i = 0; i < 3; i++)
        {
            FleshPartId part = (FleshPartId)i;
            ThighParams value = controller.GetParams(part);
            FleshTuning.ApplyFeelPreset(value, part, preset);
            controller.SetParams(part, value);
        }
        controller.BreastProfile.ApplyDanceLevel(preset);
        NativeBodyTuning.ApplyFeelPreset(controller.ButtParams, FleshPartId.Butt, preset, 0);
        controller.RequestNativeReapply(1);
        controller.Apply(resetPosition: false);
        string levelName = preset == FleshFeelPreset.Stable ? "Low" :
            preset == FleshFeelPreset.Natural ? "Medium" : "High";
        _presetFeedback = "已应用" + (preset == FleshFeelPreset.Stable ? "低 · 轻舞" : preset == FleshFeelPreset.Natural ? "中 · 律动" : "高 · 强拍");
        _feedbackUntil = Time.unscaledTime + 2.5f;
        UnityEngine.Debug.Log("FPC_PRESET_APPLY level=" + levelName +
            " scope=WholeBody modes=Preserved");
    }

    private bool DrawBoneSection(string ctrlId, string label, ThighBoneParams bone)
    {
        bool changed = false;
        GUILayout.Space(Px(4f));
        GUILayout.Label(label + "共用骨骼参数", _sectionHeading);
        float value = NumericSlider(ctrlId + "_d", bone.Damping, 0f, 1f, "阻尼");
        changed |= Mathf.Abs(value - bone.Damping) > 0.00001f;
        bone.Damping = value;
        value = NumericSlider(ctrlId + "_e", bone.Elasticity, 0f, 1f, "弹性");
        changed |= Mathf.Abs(value - bone.Elasticity) > 0.00001f;
        bone.Elasticity = value;
        value = NumericSlider(ctrlId + "_s", bone.Stiffness, 0f, 1f, "刚度");
        changed |= Mathf.Abs(value - bone.Stiffness) > 0.00001f;
        bone.Stiffness = value;
        value = NumericSlider(ctrlId + "_i", bone.Inert, 0f,
            FleshParameterRanges.CustomInertMax, "惯性");
        changed |= Mathf.Abs(value - bone.Inert) > 0.00001f;
        bone.Inert = value;
        return changed;
    }

    private bool DrawBoneAmounts(string ctrlId, ThighBoneAmounts bones, bool chainMode,
        string[] boneLabels)
    {
        bool changed = false;
        GUILayout.Space(Px(4f));
        GUILayout.Label("逐骨调节", _sectionHeading);
        string modePrefix = chainMode ? "_c" : "_s";
        for (int r = 0; r < boneLabels.Length; r++)
        {
            int i = r;
            PerBoneAmount amount = bones.Get(i);
            GUILayout.BeginHorizontal();
            bool enabled = GUILayout.Toggle(amount.Enabled, new GUIContent(boneLabels[r], "启用这段骨骼的物理输出。"), GUILayout.Width(Px(110f)));
            changed |= enabled != amount.Enabled;
            amount.Enabled = enabled;
            bool anchorOnly = chainMode && _selectedPart != (int)FleshPartId.Thigh && i == 0 && boneLabels.Length > 1;
            GUILayout.Label(new GUIContent(anchorOnly ? "瞄准" : "位移", SomaPanelText.Label(anchorOnly ? "朝向倍率" : "位移倍率").tooltip), GUILayout.Width(Px(40f)));
            float value = NumericSlider(ctrlId + modePrefix + "_b" + i + "_a",
                amount.Amp, 0f, FleshParameterRanges.BoneAmplitudeMax, "", false, anchorOnly ? "朝向倍率" : "位移倍率");
            changed |= Mathf.Abs(value - amount.Amp) > 0.00001f;
            amount.Amp = value;
            GUILayout.Label(new GUIContent("旋转", SomaPanelText.Label("旋转倍率").tooltip), GUILayout.Width(Px(40f)));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_r", amount.RotAmp,
                0f, FleshParameterRanges.RotationAmplitudeMax, 58f, "旋转倍率");
            changed |= Mathf.Abs(value - amount.RotAmp) > 0.00001f;
            amount.RotAmp = value;
            if (i + 1 < boneLabels.Length)
            {
                bool rotCalc = GUILayout.Toggle(amount.RotCalc, new GUIContent("朝向", SomaPanelText.Label("朝向下一骨").tooltip), GUILayout.Width(Px(80f)));
                changed |= rotCalc != amount.RotCalc;
                amount.RotCalc = rotCalc;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (anchorOnly)
            {
                GUILayout.Label("固定锚点使用瞄准和旋转倍率控制朝向。", _hint);
                GUILayout.EndHorizontal();
                continue;
            }
            GUILayout.Space(Px(113f));
            GUILayout.Label(new GUIContent("X", SomaPanelText.Label("轴向倍率").tooltip), GUILayout.Width(Px(16f)));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_x", amount.AxisX,
                0f, FleshParameterRanges.AxisScaleMax, 58f, "轴向倍率");
            changed |= Mathf.Abs(value - amount.AxisX) > 0.00001f;
            amount.AxisX = value;
            GUILayout.Label(new GUIContent("Y", SomaPanelText.Label("轴向倍率").tooltip), GUILayout.Width(Px(16f)));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_y", amount.AxisY,
                0f, FleshParameterRanges.AxisScaleMax, 58f, "轴向倍率");
            changed |= Mathf.Abs(value - amount.AxisY) > 0.00001f;
            amount.AxisY = value;
            GUILayout.Label(new GUIContent("Z", SomaPanelText.Label("轴向倍率").tooltip), GUILayout.Width(Px(16f)));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_z", amount.AxisZ,
                0f, FleshParameterRanges.AxisScaleMax, 58f, "轴向倍率");
            changed |= Mathf.Abs(value - amount.AxisZ) > 0.00001f;
            amount.AxisZ = value;
            GUILayout.EndHorizontal();
        }
        return changed;
    }

    private float NumericSlider(string id, float value, float min, float max, string label, bool fineNearZero = false, string helpKey = null)
    {
        GUILayout.BeginHorizontal();
        GUIContent info = SomaPanelText.Numeric(label, helpKey, min, max);
        if (label.Length > 0)
        {
            GUILayout.Label(info, GUILayout.Width(Px(108f)));
        }
        float position = Mathf.InverseLerp(min, max, value);
        if (fineNearZero) position = Mathf.Sqrt(position);
        Rect bounds = GUILayoutUtility.GetRect(Px(42), SomaPanelTheme.Row, GUILayout.ExpandWidth(true));
        float next = SomaPanelTheme.Slider(bounds, position, 0f, 1f);
        float sliderValue = next == position ? value : Mathf.Lerp(min, max, fineNearZero ? next * next : next);
        float fieldWidth = max <= FleshParameterRanges.NativeGravityMax ? 108f : 90f;
        float result = NumericCore(id, value, min, max, label.Length == 0 ? 58f : fieldWidth, sliderValue, true);
        NoteHover(bounds, info.tooltip);
        NoteHover(GUILayoutUtility.GetLastRect(), info.tooltip);
        GUILayout.EndHorizontal();
        if (label.Length > 0) GUILayout.Space(Px(3));
        return result;
    }

    private float NumericField(string id, float value, float min, float max, float width, string helpKey)
    {
        float result = NumericCore(id, value, min, max, width, value, false);
        NoteHover(GUILayoutUtility.GetLastRect(), SomaPanelText.Numeric(helpKey, null, min, max).tooltip);
        return result;
    }

    private float NumericCore(string id, float value, float min, float max, float width,
        float sliderValue, bool hasSlider)
    {
        value = FleshValue.Clamp(value, min, max, min);
        // Preserve sub-micro gravity input while hiding inverse-mapping roundoff
        // such as 0.9400001 in the ordinary controls. Stored floats stay intact.
        string format = max <= FleshParameterRanges.NativeGravityMax ? "0.########" : "0.######";
        bool sliderMoved = hasSlider && sliderValue != value;
        if (sliderMoved) value = FleshValue.Clamp(sliderValue, min, max, value);
        string buffer;
        float last;
        if (!_editBuffers.TryGetValue(id, out buffer) || !_lastValues.TryGetValue(id, out last) ||
            last != value || sliderMoved)
            buffer = value.ToString(format, CultureInfo.InvariantCulture);
        GUI.SetNextControlName(id);
        string text = GUILayout.TextField(buffer, _number, GUILayout.Width(Px(width)));
        bool focused = GUI.GetNameOfFocusedControl() == id;
        float parsed;
        if (focused && text != buffer &&
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed) &&
            FleshValue.IsFinite(parsed))
            value = FleshValue.Clamp(parsed, min, max, value);
        // Keep partial entries such as "-" or "0." while editing. On blur show
        // exactly the value accepted by this control, including range clamping.
        _editBuffers[id] = focused ? text : value.ToString(format, CultureInfo.InvariantCulture);
        _lastValues[id] = value;
        return value;
    }

    private string[] GetPresetFiles(bool refresh = false)
    {
        string directory = PresetDirectory.Value;
        if (!refresh && _listedPresetDirectory == directory && Time.realtimeSinceStartup < _nextPresetScan)
            return _presetFiles;
        _listedPresetDirectory = directory;
        _nextPresetScan = Time.realtimeSinceStartup + 1f;
        _presetFiles = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.xml") : new string[0];
        for (int i = 0; i < _presetFiles.Length; i++)
            _presetFiles[i] = Path.GetFileName(_presetFiles[i]);
        Array.Sort(_presetFiles, StringComparer.OrdinalIgnoreCase);
        return _presetFiles;
    }

    private static string EnsureXml(string name)
    {
        string text = name == null ? string.Empty : name.Trim();
        // Never let a preset name escape the preset directory or create nested paths.
        char[] invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < invalid.Length; i++)
        {
            text = text.Replace(invalid[i], '_');
        }
        text = text.Replace('\\', '_').Replace('/', '_').Trim();
        if (text.Length == 0)
        {
            return "我的预设.xml";
        }
        if (!text.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            text += ".xml";
        }
        return text;
    }

    private static ThighController FindBustOwner(BustSoft value)
    {
        for (int i = 0; i < Controllers.Count; i++)
        {
            ThighController controller = Controllers[i];
            if (controller != null && controller.OwnsBustSoft(value))
                return controller;
        }
        return null;
    }

    private static ThighController FindBustOwner(BustGravity value)
    {
        for (int i = 0; i < Controllers.Count; i++)
        {
            ThighController controller = Controllers[i];
            if (controller != null && controller.OwnsBustGravity(value))
                return controller;
        }
        return null;
    }

    [HarmonyPatch(typeof(BustSoft), "ReCalc")]
    private static class BustSoftReCalcPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(BustSoft __instance)
        {
            // PushUp may update the card softness value, but the game must not
            // overwrite Soma's active DynamicBone table. This is BPC's behavior.
            if (FindBustOwner(__instance) == null)
                return true;
            if (!_loggedBustSoftGuard)
            {
                _loggedBustSoftGuard = true;
                _runtimeLog?.LogInfo("FPC_NATIVE_GUARD blocked BustSoft.ReCalc overwrite.");
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(BustGravity), "ReCalc")]
    private static class BustGravityReCalcPatch
    {
        [HarmonyPrefix]
        private static bool Prefix(BustGravity __instance)
        {
            if (FindBustOwner(__instance) == null)
                return true;
            if (!_loggedBustGravityGuard)
            {
                _loggedBustGravityGuard = true;
                _runtimeLog?.LogInfo("FPC_NATIVE_GUARD blocked BustGravity.ReCalc overwrite.");
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(ChaControl), "SetClothesState")]
    private static class ClothesStateChangedPatch
    {
        [HarmonyPostfix]
        private static void Postfix(ChaControl __instance)
        {
            for (int i = 0; i < Controllers.Count; i++)
            {
                ThighController controller = Controllers[i];
                if (controller != null && controller.ChaControlMatches(__instance))
                {
                    controller.OnClothesStateChanged();
                    break;
                }
            }
        }
    }

}
