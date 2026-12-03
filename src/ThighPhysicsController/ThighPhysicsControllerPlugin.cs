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
using KKAPI.Studio.SaveLoad;
using Studio;
using UnityEngine;

namespace ThighPhysicsController;

[BepInDependency("marco.kkapi")]
[BepInPlugin("codex.koikatumanager.thighphysicscontroller", "Soma Dynamics", "2.0.1.0")]
[DefaultExecutionOrder(-1000)]
public class ThighPhysicsControllerPlugin : BaseUnityPlugin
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
    internal static ConfigEntry<bool> DebugLogFlesh;
    internal static ConfigEntry<bool> DebugDumpSkeleton;
    internal static ConfigEntry<string> PresetDirectory;

    internal static readonly List<ThighController> Controllers = new List<ThighController>();
    internal static readonly Dictionary<string, FleshProfile> MemoryProfiles =
        new Dictionary<string, FleshProfile>();

    private const int DefaultPanelWidth = 570;
    private const int MinPanelWidth = 450;
    private const int MinPanelHeight = 275;
    private ConfigEntry<int> _panelWidth, _panelHeight;
    private Rect _windowRect = new Rect(20f, 20f, DefaultPanelWidth, 429f);
    private Vector2 _resizeStartMouse, _resizeStartSize;
    private int _resizeControl;
    private GUIStyle _resizeGrip;
    private bool _showWindow;
    private static volatile bool _maleDefaultsApplyPending;
    private int _selected = -1;
    private int _selectedInstanceId = -1;
    private int _selectedPart;
    private int _presetIndex;
    private string[] _presetFiles = new string[0];
    private string _listedPresetDirectory;
    private float _nextPresetScan;
    private string _presetName = "MyPreset.xml";
    private bool _advancedMode;
    private int _page, _toolPage;
    private bool _characterMenu;
    private Vector2 _characterScroll;
    private GUIStyle _heading, _nav, _activeNav, _slider, _thumb;
    private Texture2D _trackBase, _trackFill;
    private readonly List<Texture2D> _panelTextures = new List<Texture2D>();
    private string _presetFeedback;
    private float _feedbackUntil;
    private readonly NativeBoneParams _nativePreview = new NativeBoneParams();
    private readonly ThighParams _softnessPreview = ThighParams.CreateDefault();
    private static readonly string[] PartNames = { "大腿", "手臂", "腹部", "胸部", "臀部" };
    private static readonly string[] Pages = { "常用调节", "高级调节", "设置与文件" };
    private static readonly string[] ToolPages = { "全身联调", "默认值", "Timeline", "预设文件" };
    private static readonly string[][] BoneLabels = { new[] { "thigh01", "thigh02", "thigh03", "leg02" },
        new[] { "arm01", "arm02", "arm03" }, new[] { "waist01" } };
    private static readonly string[] BreastBones = { "cf_j_bust01", "cf_j_bust02", "cf_j_bust03" };
    private static readonly string[] ButtBones = { "cf_d_siri01", "cf_j_siri_01" };
    private Vector2 _scroll = Vector2.zero;
    private GUIStyle _windowStyle;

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
        _panelWidth = Config.Bind("Panel", "Width", DefaultPanelWidth, "Panel width in pixels.");
        _panelHeight = Config.Bind("Panel", "Height", 0, "Panel height in pixels. Zero fits the selected tab.");
        WindowKey = Config.Bind("General", "Window key",
            new KeyboardShortcut(KeyCode.Insert),
            "Toggle the flesh physics window.");
        AutoApply = Config.Bind("General", "Auto apply on load", true,
            "Create and apply thigh dynamic bones on every character load.");
        ForceEnable = Config.Bind("General", "Force enable", true,
            "Re-enable flesh physics even when the card disabled it.");
        RememberPerCharacter = Config.Bind("General", "Remember per-character settings", true,
            "Keep this session's flesh physics settings per character " +
            "(name+sex+personality) and sync same-name characters in the scene.");
        AutoFixSpringDrift = Config.Bind("General", "Auto fix spring drift", true,
            "Slowly ease spring-mode base drift back to the card pose so dancing " +
            "does not progressively deform the thighs.");
        AutoResetPoseOnStudioChange = Config.Bind("General",
            "Auto reset pose on Studio character or animation change", true,
            "Remove Soma's own deformation before Studio changes a character or animation, " +
            "then adopt the settled Timeline/Animator pose as the Chain rest frame.");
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

    private void Start()
    {
        InstallPushupCompatibilityBridge();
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
        foreach (Texture2D texture in _panelTextures) UnityEngine.Object.Destroy(texture);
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
        if (character == null || !AutoResetPoseOnStudioChange.Value)
            return;
        ThighController controller = FindController(character.charInfo);
        if (controller != null)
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
        GUI.matrix = Matrix4x4.identity;
        if (_windowStyle == null)
        {
            PreparePanelStyles();
        }
        if (_resizeControl == 0)
        {
            int height = _panelHeight.Value > 0 ? _panelHeight.Value : (_page == 0 ? 429 : 679);
            _windowRect.width = ClampPanelSize(_panelWidth.Value, MinPanelWidth, Screen.width);
            _windowRect.height = ClampPanelSize(height, MinPanelHeight, Screen.height);
        }
        _windowRect.x = Mathf.Clamp(_windowRect.x, 0f, Mathf.Max(0f, Screen.width - _windowRect.width));
        _windowRect.y = Mathf.Clamp(_windowRect.y, 0f, Mathf.Max(0f, Screen.height - _windowRect.height));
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

    private static float ClampPanelSize(float value, int minimum, float available)
    {
        return Mathf.Clamp(value, Mathf.Min(minimum, available), available);
    }

    private static Rect ResizeGripRect(Rect panel)
    {
        return new Rect(panel.xMax - 89f, panel.yMax - 27f, 89f, 27f);
    }

    private void HandlePanelResize()
    {
        Event e = Event.current;
        int id = GUIUtility.GetControlID("SomaPanelResize".GetHashCode(), FocusType.Passive);
        if (_resizeControl == 0)
        {
            if (e.type != EventType.MouseDown || e.button != 0 || GUIUtility.hotControl != 0 ||
                !ResizeGripRect(_windowRect).Contains(e.mousePosition)) return;
            _resizeControl = id;
            GUIUtility.hotControl = id;
            _resizeStartMouse = e.mousePosition;
            _resizeStartSize = new Vector2(_windowRect.width, _windowRect.height);
            e.Use();
            return;
        }
        if (e.rawType == EventType.Ignore)
        {
            FinishPanelResize();
            return;
        }
        if (e.button != 0 || (e.rawType != EventType.MouseDrag && e.rawType != EventType.MouseUp)) return;
        Vector2 size = _resizeStartSize + (e.mousePosition - _resizeStartMouse);
        _windowRect.width = ClampPanelSize(size.x, MinPanelWidth, Screen.width - _windowRect.x);
        _windowRect.height = ClampPanelSize(size.y, MinPanelHeight, Screen.height - _windowRect.y);
        if (e.rawType == EventType.MouseUp) FinishPanelResize();
        e.Use();
    }

    private void FinishPanelResize()
    {
        if (GUIUtility.hotControl == _resizeControl) GUIUtility.hotControl = 0;
        _resizeControl = 0;
        if (_windowRect.width == _resizeStartSize.x && _windowRect.height == _resizeStartSize.y) return;
        _panelWidth.Value = Mathf.RoundToInt(_windowRect.width);
        _panelHeight.Value = Mathf.RoundToInt(_windowRect.height);
    }

    private void DrawResizeGrip()
    {
        Rect hit = ResizeGripRect(new Rect(0f, 0f, _windowRect.width, _windowRect.height));
        Rect face = new Rect(hit.x + 1f, hit.y + 1f, hit.width - 7f, hit.height - 6f);
        GUI.Box(face, "拖动缩放", _resizeGrip);
        if (Event.current.type != EventType.Repaint) return;
        for (int row = 0; row < 3; row++)
            for (int col = 0; col <= row; col++)
                GUI.DrawTexture(new Rect(face.xMax - 6f - 4f * col, face.yMax - 13f + 4f * row,
                    2f, 2f), _trackFill);
    }

    private static int GetWindowId()
    {
        return Mathf.Abs("ThighPhysicsController".GetHashCode()) % 900000;
    }

    private Texture2D PanelFill(float red, float green, float blue)
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.hideFlags = HideFlags.HideAndDontSave;
        texture.SetPixel(0, 0, new Color(red, green, blue, 1f));
        texture.Apply();
        _panelTextures.Add(texture);
        return texture;
    }

    private void PreparePanelStyles()
    {
        Texture2D surface = PanelFill(0.30f, 0.35f, 0.39f);
        Texture2D tile = PanelFill(0.43f, 0.48f, 0.53f);
        Texture2D accent = PanelFill(0.17f, 0.58f, 0.57f);
        _windowStyle = new GUIStyle(GUI.skin.window);
        _windowStyle.normal.background = _windowStyle.onNormal.background = surface;
        _windowStyle.focused.background = _windowStyle.onFocused.background = surface;
        _windowStyle.padding = new RectOffset(14, 14, 9, 34);
        _heading = new GUIStyle(GUI.skin.label) { fontSize = 19, fontStyle = FontStyle.Bold };
        _heading.normal.textColor = new Color(0.65f, 0.93f, 0.88f);
        _nav = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleCenter, fixedHeight = 28f };
        _nav.normal.background = tile;
        _nav.hover.background = _nav.active.background = accent;
        _nav.normal.textColor = _nav.hover.textColor = _nav.active.textColor = Color.white;
        _resizeGrip = new GUIStyle(_nav) {
            alignment = TextAnchor.MiddleLeft, fixedHeight = 0f, fontSize = 12,
            padding = new RectOffset(7, 15, 0, 0)
        };
        _activeNav = new GUIStyle(_nav);
        _activeNav.normal.background = accent;
        _activeNav.fontStyle = FontStyle.Bold;
        _slider = new GUIStyle { padding = new RectOffset(2, 2, 0, 0) };
        _trackBase = PanelFill(0.52f, 0.59f, 0.64f);
        _trackFill = PanelFill(0.42f, 0.76f, 0.72f);
        _thumb = new GUIStyle(GUI.skin.horizontalSliderThumb) { fixedWidth = 12f, fixedHeight = 13f };
        _thumb.normal.background = _thumb.hover.background = _thumb.active.background = PanelFill(0.60f, 0.91f, 0.84f);
    }

    private int PanelTabs(int selected, string[] names)
    {
        GUILayout.BeginHorizontal();
        for (int i = 0; i < names.Length; i++)
            if (GUILayout.Button(names[i], i == selected ? _activeNav : _nav, GUILayout.ExpandWidth(true)))
                selected = i;
        GUILayout.EndHorizontal();
        return selected;
    }

    private void WindowFunction(int windowId)
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label("Soma Dynamics", _heading);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("关闭", _nav, GUILayout.Width(48f)))
        {
            _showWindow = false;
            SetInputPatches(false);
        }
        GUILayout.EndHorizontal();
        if (Controllers.Count == 0)
        {
            GUILayout.Label("载入角色后即可调节物理。");
        }
        else
        {
            if (_selected < 0 || _selected >= Controllers.Count) _selected = 0;
            if (_selectedInstanceId >= 0 && Controllers[_selected].GetInstanceID() != _selectedInstanceId)
            {
                for (int i = 0; i < Controllers.Count; i++)
                    if (Controllers[i].GetInstanceID() == _selectedInstanceId) { _selected = i; break; }
            }
            ThighController controller = Controllers[_selected];
            _selectedInstanceId = controller.GetInstanceID();
            GUILayout.BeginHorizontal();
            GUILayout.Label("当前角色", GUILayout.Width(70f));
            if (Controllers.Count == 1) GUILayout.Label(controller.DisplayName);
            else if (GUILayout.Button(controller.DisplayName + "  ▾", _nav)) _characterMenu = !_characterMenu;
            GUILayout.EndHorizontal();
            if (_characterMenu && Controllers.Count > 1)
            {
                _characterScroll = GUILayout.BeginScrollView(_characterScroll, GUILayout.Height(Mathf.Min(110f, Controllers.Count * 33f)));
                for (int i = 0; i < Controllers.Count; i++)
                    if (GUILayout.Button(Controllers[i].DisplayName, i == _selected ? _activeNav : _nav))
                    {
                        _selected = i;
                        _selectedInstanceId = Controllers[i].GetInstanceID();
                        _characterMenu = false;
                    }
                GUILayout.EndScrollView();
            }
            int page = PanelTabs(_page, Pages);
            if (page != _page) { _page = page; _scroll = Vector2.zero; GUI.FocusControl(""); }
            _advancedMode = _page == 1;
            _scroll = GUILayout.BeginScrollView(_scroll);
            DrawControllerPanel(Controllers[_selected]);
            GUILayout.EndScrollView();
        }
        DrawResizeGrip();
        GUI.DragWindow(new Rect(0f, 0f, _windowRect.width - 80f, 32f));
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
            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            GUILayout.Label("舞蹈预设", GUILayout.Width(70f));
            if (GUILayout.Button("低 · 轻舞", _nav)) ApplyFeelPreset(controller, FleshFeelPreset.Stable);
            if (GUILayout.Button("中 · 律动", _nav)) ApplyFeelPreset(controller, FleshFeelPreset.Natural);
            if (GUILayout.Button("高 · 强拍", _nav)) ApplyFeelPreset(controller, FleshFeelPreset.Dance);
            GUILayout.EndHorizontal();
        }
        GUILayout.Space(4f);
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
            " 启用" + partLabel + "物理");
        if (newPartEnabled != oldPartEnabled)
        {
            part.Enabled = newPartEnabled;
            controller.Apply(resetPosition: false);
        }


        bool gamePhysics = part.GamePhysics;
        GUILayout.BeginHorizontal();
        GUILayout.Label("求解模式", GUILayout.Width(80f));
        if (GUILayout.Button("弹簧 Spring", !gamePhysics ? _activeNav : _nav, GUILayout.Width(130f)) && gamePhysics)
        {
            part.GamePhysics = false;
        }
        if (GUILayout.Button("链式 Chain", gamePhysics ? _activeNav : _nav, GUILayout.Width(130f)) && !gamePhysics)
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
        if (!_advancedMode)
        {
            GUILayout.Space(6f);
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
            if (customSoftness) GUILayout.Label("＊逐骨数值已自定义，柔顺度按当前惯性显示。");
            if (Time.unscaledTime < _feedbackUntil) GUILayout.Label(_presetFeedback);
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("恢复姿态", _nav))
                controller.ClearDeformation();
            if (GUILayout.Button("重设本部位", _nav))
            {
                controller.SetParams(partId, ThighParams.CreatePartDefaults(partId));
                controller.ClearDeformation();
                controller.Apply(resetPosition: true);
            }
            GUILayout.EndHorizontal();
            return;
        }

        GUILayout.Label("动作增益  Motion gain (0–10)");
        part.MotionGain = NumericSlider(ctrlId + "_mg", part.MotionGain, 0f,
            FleshParameterRanges.MotionGainMax, "");
        if (part.GamePhysics)
        {
            GUILayout.Space(6f);
            GUILayout.Label("链式求解参数  Chain solver");
            ChainParams chain = part.Chain;
            GUILayout.Label("Weight");
            chain.Weight = NumericSlider(ctrlId + "_cw", chain.Weight, 0f,
                FleshParameterRanges.WeightMax, "");
            GUILayout.Label("Gravity");
            chain.Gravity = NumericSlider(ctrlId + "_cg", chain.Gravity,
                -FleshParameterRanges.GravityMax, FleshParameterRanges.GravityMax, "");
            chain.Damping = NumericSlider(ctrlId + "_cd", chain.Damping, 0f, 1f, "Damping");
            chain.Elasticity = NumericSlider(ctrlId + "_ce", chain.Elasticity, 0f, 1f, "Elasticity");
            chain.Stiffness = NumericSlider(ctrlId + "_cs", chain.Stiffness, 0f, 1f, "Stiffness");
            chain.Inert = NumericSlider(ctrlId + "_ci", chain.Inert, 0f,
                FleshParameterRanges.CustomInertMax, "Inert");
            chain.JitterFreq = NumericSlider(ctrlId + "_cjf", chain.JitterFreq, 0f,
                FleshParameterRanges.JitterFrequencyMax,
                "回弹速度");
        }
        else
        {
            GUILayout.Label("Weight");
            part.Weight = NumericSlider(ctrlId + "_w", part.Weight, 0f,
                FleshParameterRanges.WeightMax, "");
            GUILayout.Label("Gravity");
            part.Gravity = NumericSlider(ctrlId + "_g", part.Gravity,
                -FleshParameterRanges.GravityMax, FleshParameterRanges.GravityMax, "");
            part.JitterFreq = NumericSlider(ctrlId + "_jf", part.JitterFreq, 0f,
                FleshParameterRanges.JitterFrequencyMax,
                "回弹速度");
            part.MotionSmooth = NumericSlider(ctrlId + "_ms", part.MotionSmooth, 0.05f,
                FleshParameterRanges.MotionSmoothMax,
                "输入跟随");
            DrawBoneSection(ctrlId, partLabel + " flesh (shared)", part.Thigh00);
        }

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("恢复姿态  Restore pose"))
            controller.ClearDeformation();
        if (GUILayout.Button("恢复推荐基线  Reset"))
        {
            controller.SetParams(partId, ThighParams.CreatePartDefaults(partId));
            controller.ClearDeformation();
            controller.Apply(resetPosition: true);
        }
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        DrawBoneAmounts(ctrlId, part.GamePhysics ? part.ChainBones : part.Bones,
            part.GamePhysics, BoneLabels[_selectedPart]);
    }

    private GUILayoutOption HintWidth()
    {
        return GUILayout.Width(Mathf.Max(1f, _windowRect.width - _windowStyle.padding.horizontal - 24f));
    }

    private void DrawProfilePanel(ThighController controller)
    {
        GUILayout.Label("配置文件（全角色）  Profile import / export");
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
            GUILayout.Label("暂无配置文件  No profiles");
        }
        GUILayout.BeginHorizontal();
        _presetName = GUILayout.TextField(_presetName, 120);
        if (GUILayout.Button("保存当前设置  Save"))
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
        if (GUILayout.Button("应用所选  Apply") && presetFiles.Length > 0)
        {
            controller.LoadPreset(Path.Combine(PresetDirectory.Value, presetFiles[_presetIndex]));
            controller.Apply(resetPosition: true);
        }
        if (GUILayout.Button("浏览文件  Browse..."))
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
        if (GUILayout.Button("设为默认  Set default") && presetFiles.Length > 0)
        {
            DefaultPreset.Value = presetFiles[_presetIndex];
            Logger.LogInfo("FPC_PRESET_APPLY default preset set to " + DefaultPreset.Value);
        }
        if (GUILayout.Button("清除默认  Clear default"))
        {
            DefaultPreset.Value = "";
            Logger.LogInfo("FPC_PRESET_APPLY default preset cleared");
        }
        if (GUILayout.Button("导出  Export"))
        {
            string targetPath;
            if (WindowsFileDialog.ShowSave(PresetDirectory.Value, EnsureXml(_presetName), out targetPath))
            {
                controller.SavePreset(targetPath);
            }
        }
        GUILayout.EndHorizontal();
        GUILayout.Label(string.IsNullOrEmpty(DefaultPreset.Value)
            ? "默认预设：未设置；无卡数据的角色使用内置参数。"
            : "默认预设：" + DefaultPreset.Value + "（无卡数据的角色自动应用）",
            HintWidth());
    }

    private void DrawTimelinePanel()
    {
        GUILayout.Label("Timeline 兼容  Timeline compatibility");
        int timelineMode = !TimelinePlaybackSpringFallback.Value ? 0
            : TimelineSpringFallbackAuto.Value ? 2 : 1;
        int newTimelineMode = timelineMode;
        GUILayout.BeginHorizontal();
        if (GUILayout.Toggle(timelineMode == 0, "关闭  Off") && timelineMode != 0)
        {
            newTimelineMode = 0;
        }
        if (GUILayout.Toggle(timelineMode == 1, "手动  Manual") && timelineMode != 1)
        {
            newTimelineMode = 1;
        }
        if (GUILayout.Toggle(timelineMode == 2, "自动  Auto") && timelineMode != 2)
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
            GUILayout.Label("默认关闭；只在遇到播放即扭曲的特殊场景时开启。",
                HintWidth());
        }
        else if (newTimelineMode == 1)
        {
            GUILayout.Label(TimelineConstraintBridge.IsTimelinePlaying()
                ? "状态：Timeline 播放中，Chain 部位正在临时使用 Spring；停止后自动恢复。"
                : "状态：待命；仅在 Timeline 播放期间生效，不改角色卡模式。",
                HintWidth());
        }
        else
        {
            GUILayout.Label(TimelineConstraintBridge.IsTimelinePlaying()
                ? "状态：自动模式——仅 Timeline 实际驱动（NodesConstraints）的角色临时使用 Spring。"
                : "状态：自动待命——播放 Timeline 并驱动角色时自动生效，不改角色卡模式。",
                HintWidth());
        }
        string timelineHotkey = TimelineSpringFallbackKey.Value.MainKey == KeyCode.None
            ? "未设置（可在 F1 配置）"
            : TimelineSpringFallbackKey.Value.ToString();
        GUILayout.Label("快捷键：" + timelineHotkey, HintWidth());


    }

    private void DrawDefaultsPanel()
    {
        GUILayout.Label("默认值  Defaults (global)");
        DrawDefaultToggle(DisableMaleByDefault, " 男性角色默认关闭  Disable males by default");
        GUILayout.Label("男性载入时关闭全部位；可手动开启，换装保留手动选择。", HintWidth());
        bool defaultsChanged = false;
        defaultsChanged |= DrawDefaultToggle(DefaultThighEnabled, " 默认启用 大腿 Thigh");
        defaultsChanged |= DrawDefaultToggle(DefaultArmEnabled, " 默认启用 手臂 Arm");
        defaultsChanged |= DrawDefaultToggle(DefaultBellyEnabled, " 默认启用 腹部 Belly");
        defaultsChanged |= DrawDefaultToggle(DefaultBreastEnabled, " 默认启用 胸部 Breast");
        defaultsChanged |= DrawDefaultToggle(DefaultButtEnabled, " 默认启用 臀部 Butt");
        bool oldApplyAll = ApplyDefaultsToAllCharacters.Value;
        bool newApplyAll = GUILayout.Toggle(oldApplyAll,
            " 应用到所有角色（覆盖卡片保存的启用状态）");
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
            ? "已对所有角色立即生效；新加载的角色也按此开关。"
            : "仅对新加载且无卡数据的角色生效（勾选上面这项可立即应用到已加载角色）。",
            HintWidth());
    }

    private static bool DrawDefaultToggle(ConfigEntry<bool> entry, string label)
    {
        bool oldValue = entry.Value;
        bool newValue = GUILayout.Toggle(oldValue, label);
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

        GUILayout.Label("全身控制  Global controls");
        GUILayout.Label("数值显示五个部位的平均值。调整某一项会把五个部位的该项设为同值。",
            HintWidth());
        if (breast.AdvancedOverride || butt.AdvancedOverride)
            GUILayout.Label("胸臀含逐骨覆盖。全身强度或柔顺度会切回推荐映射，动作响应可独立调整。");
        GUILayout.Label("摆动强度  Swing");
        float newStrength = NumericSlider(ctrlId + "_strength", strength, 0f,
            FleshParameterRanges.TargetMax, "");
        GUILayout.Label("柔顺度  Softness");
        float newSoftness = NumericSlider(ctrlId + "_softness", softness, 0f,
            FleshParameterRanges.TargetMax, "");
        GUILayout.Label("动作响应  Motion response");
        float newMotion = NumericSlider(ctrlId + "_motion", motion, 0f,
            FleshParameterRanges.TargetMax, "");
        bool setStrength = Mathf.Abs(newStrength - strength) > 0.00001f;
        bool setSoftness = Mathf.Abs(newSoftness - softness) > 0.00001f;
        bool setMotion = Mathf.Abs(newMotion - motion) > 0.00001f;
        if (setStrength || setSoftness || setMotion)
        {
            controller.SetWholeBodyTargets(newStrength, newSoftness, newMotion,
                setStrength, setSoftness, setMotion);
        }

        GUILayout.Label("大腿、手臂、腹部求解器  Limb and belly solver");
        ThighParams wholeThigh = controller.GetParams(FleshPartId.Thigh);
        ThighParams wholeArm = controller.GetParams(FleshPartId.Arm);
        ThighParams wholeBelly = controller.GetParams(FleshPartId.Belly);
        bool allSpring = !wholeThigh.GamePhysics && !wholeArm.GamePhysics &&
                         !wholeBelly.GamePhysics;
        bool allChain = wholeThigh.GamePhysics && wholeArm.GamePhysics &&
                        wholeBelly.GamePhysics;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button((allSpring ? "● " : "○ ") + "全部弹簧  All Spring") && !allSpring)
        {
            SetAllPartsMode(controller, false);
        }
        if (GUILayout.Button((allChain ? "● " : "○ ") + "全部链式  All Chain") && !allChain)
        {
            SetAllPartsMode(controller, true);
        }
        GUILayout.EndHorizontal();
        GUILayout.Label("实时生效 · 随角色卡保存  Live · Saved with character card");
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
        GUILayout.Space(6f);
        if (_advancedMode) GUILayout.Label("游戏原生碰撞链");
        bool newEnabled = GUILayout.Toggle(part.Enabled,
            " 启用" + partLabel + "物理");
        if (newEnabled != oldEnabled)
        {
            part.Enabled = newEnabled;
        }
        if (partId == FleshPartId.Breast)
            GUILayout.Label("穿着状态　" + controller.CurrentBustStateLabel,
                HintWidth());

        GUILayout.Space(6f);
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
        bool simpleChanged = Mathf.Abs(part.Strength - oldStrength) > 0.00001f ||
                             Mathf.Abs(part.Softness - oldSoftness) > 0.00001f ||
                             Mathf.Abs(part.MotionResponse - oldResponse) > 0.00001f;
        if (part.AdvancedOverride && GUILayout.Button("切回推荐映射  Use mapped values"))
        {
            part.AdvancedOverride = false;
            simpleChanged = true;
        }

        bool advancedChanged = false;
        if (_advancedMode)
        {
            float oldGravity = part.Gravity;
            GUILayout.Label("重力  Gravity");
            part.Gravity = NumericSlider(ctrlId + "_native_gravity", part.Gravity,
                -FleshParameterRanges.NativeGravityMax,
                FleshParameterRanges.NativeGravityMax, "");
            advancedChanged = part.Gravity != oldGravity;
            if (!part.AdvancedOverride && GUILayout.Button("从当前生效值开始逐骨编辑  Edit effective values"))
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
                GUILayout.Button("应用到全部胸部状态  Apply to all breast states"))
            {
                controller.CopyCurrentBreastToAllStates();
            }
        }

        if (!_advancedMode && Time.unscaledTime < _feedbackUntil) GUILayout.Label(_presetFeedback);
        if (oldEnabled != part.Enabled || simpleChanged || advancedChanged)
            controller.RequestNativeReapply(1);

        GUILayout.Space(6f);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("恢复推荐基线  Reset"))
        {
            controller.SetNativeParams(partId, NativeBodyParams.CreateDefault(partId));
            controller.Apply(resetPosition: true);
            GUILayout.EndHorizontal();
            return;
        }
        GUILayout.EndHorizontal();
        GUILayout.Label("保留游戏碰撞；参数实时生效并随角色卡保存。",
            HintWidth());
    }

    private bool DrawNativeBoneEditor(string ctrlId, int index, string label,
        NativeBoneParams bone)
    {
        bool changed = false;
        GUILayout.Space(4f);
        GUILayout.Label(label);
        bool rotation = GUILayout.Toggle(bone.IsRotationCalc, " RotationCalc");
        if (rotation != bone.IsRotationCalc)
        {
            bone.IsRotationCalc = rotation;
            changed = true;
        }
        float value = NumericSlider(ctrlId + "_nb" + index + "_d", bone.Damping,
            0f, 1f, "Damping");
        changed |= Mathf.Abs(value - bone.Damping) > 0.00001f;
        bone.Damping = value;
        value = NumericSlider(ctrlId + "_nb" + index + "_e", bone.Elasticity,
            0f, 1f, "Elasticity");
        changed |= Mathf.Abs(value - bone.Elasticity) > 0.00001f;
        bone.Elasticity = value;
        value = NumericSlider(ctrlId + "_nb" + index + "_s", bone.Stiffness,
            0f, 1f, "Stiffness");
        changed |= Mathf.Abs(value - bone.Stiffness) > 0.00001f;
        bone.Stiffness = value;
        value = NumericSlider(ctrlId + "_nb" + index + "_i", bone.Inert,
            0f, 1f, "Inert");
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
        GUILayout.Space(4f);
        GUILayout.Label("共享骨骼参数  Shared bone · " + label);
        float value = NumericSlider(ctrlId + "_d", bone.Damping, 0f, 1f, "Damping");
        changed |= Mathf.Abs(value - bone.Damping) > 0.00001f;
        bone.Damping = value;
        value = NumericSlider(ctrlId + "_e", bone.Elasticity, 0f, 1f, "Elasticity");
        changed |= Mathf.Abs(value - bone.Elasticity) > 0.00001f;
        bone.Elasticity = value;
        value = NumericSlider(ctrlId + "_s", bone.Stiffness, 0f, 1f, "Stiffness");
        changed |= Mathf.Abs(value - bone.Stiffness) > 0.00001f;
        bone.Stiffness = value;
        value = NumericSlider(ctrlId + "_i", bone.Inert, 0f,
            FleshParameterRanges.CustomInertMax, "Inert");
        changed |= Mathf.Abs(value - bone.Inert) > 0.00001f;
        bone.Inert = value;
        GUILayout.Label("参数实时生效；安全限制由求解器统一处理。",
            HintWidth());
        return changed;
    }

    private bool DrawBoneAmounts(string ctrlId, ThighBoneAmounts bones, bool chainMode,
        string[] boneLabels)
    {
        bool changed = false;
        GUILayout.Space(4f);
        GUILayout.Label("逐骨参数  Per-bone · " + (chainMode ? "Chain" : "Spring") +
            " · Amp 位移倍率 / Rot 旋转倍率 / RC 朝向下一骨");
        string modePrefix = chainMode ? "_c" : "_s";
        for (int r = 0; r < boneLabels.Length; r++)
        {
            int i = r;
            PerBoneAmount amount = bones.Get(i);
            GUILayout.BeginHorizontal();
            bool enabled = GUILayout.Toggle(amount.Enabled, boneLabels[r], GUILayout.Width(120f));
            changed |= enabled != amount.Enabled;
            amount.Enabled = enabled;
            bool anchorOnly = chainMode && _selectedPart != (int)FleshPartId.Thigh && i == 0 && boneLabels.Length > 1;
            GUILayout.Label(anchorOnly ? "瞄准" : "Amp", GUILayout.Width(32f));
            float value = NumericSlider(ctrlId + modePrefix + "_b" + i + "_a",
                amount.Amp, 0f, FleshParameterRanges.BoneAmplitudeMax, "");
            changed |= Mathf.Abs(value - amount.Amp) > 0.00001f;
            amount.Amp = value;
            GUILayout.Label("Rot", GUILayout.Width(28f));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_r", amount.RotAmp,
                0f, FleshParameterRanges.RotationAmplitudeMax, 52f);
            changed |= Mathf.Abs(value - amount.RotAmp) > 0.00001f;
            amount.RotAmp = value;
            if (i + 1 < boneLabels.Length)
            {
                bool rotCalc = GUILayout.Toggle(amount.RotCalc, "RC", GUILayout.Width(38f));
                changed |= rotCalc != amount.RotCalc;
                amount.RotCalc = rotCalc;
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (anchorOnly)
            {
                GUILayout.Label("固定锚点  ·  朝向下一骨时使用瞄准与旋转倍率");
                GUILayout.EndHorizontal();
                continue;
            }
            GUILayout.Space(124f);
            GUILayout.Label("X", GUILayout.Width(16f));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_x", amount.AxisX,
                0f, FleshParameterRanges.AxisScaleMax, 52f);
            changed |= Mathf.Abs(value - amount.AxisX) > 0.00001f;
            amount.AxisX = value;
            GUILayout.Label("Y", GUILayout.Width(16f));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_y", amount.AxisY,
                0f, FleshParameterRanges.AxisScaleMax, 52f);
            changed |= Mathf.Abs(value - amount.AxisY) > 0.00001f;
            amount.AxisY = value;
            GUILayout.Label("Z", GUILayout.Width(16f));
            value = NumericField(ctrlId + modePrefix + "_b" + i + "_z", amount.AxisZ,
                0f, FleshParameterRanges.AxisScaleMax, 52f);
            changed |= Mathf.Abs(value - amount.AxisZ) > 0.00001f;
            amount.AxisZ = value;
            GUILayout.EndHorizontal();
        }
        return changed;
    }

    private float NumericSlider(string id, float value, float min, float max, string label, bool fineNearZero = false)
    {
        GUILayout.BeginHorizontal();
        if (label.Length > 0)
        {
            GUILayout.Label(label, GUILayout.Width(80f));
        }
        float position = Mathf.InverseLerp(min, max, value);
        if (fineNearZero) position = Mathf.Sqrt(position);
        Rect bounds = GUILayoutUtility.GetRect(42f, 21f, GUILayout.ExpandWidth(true));
        if (Event.current.type == EventType.Repaint)
        {
            Rect rail = new Rect(bounds.x + 7f, bounds.center.y - 2f, Mathf.Max(0f, bounds.width - 14f), 4f);
            GUI.DrawTexture(rail, _trackBase);
            rail.width *= position;
            if (rail.width > 0f) GUI.DrawTexture(rail, _trackFill);
        }
        float next = GUI.HorizontalSlider(bounds, position, 0f, 1f, _slider, _thumb);
        float sliderValue = next == position ? value : Mathf.Lerp(min, max, fineNearZero ? next * next : next);
        float result = NumericCore(id, value, min, max, 72f, sliderValue, true);
        GUILayout.EndHorizontal();
        return result;
    }

    private float NumericField(string id, float value, float min, float max, float width)
    {
        return NumericCore(id, value, min, max, width, value, false);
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
        string text = GUILayout.TextField(buffer, GUILayout.Width(width));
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
            return "MyPreset.xml";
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
