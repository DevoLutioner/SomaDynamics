using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

using static ThighPhysicsController.SomaPanelUnits;
using static ThighPhysicsController.SomaLanguage;
namespace ThighPhysicsController;

// Rasterize glyphs at the requested pixel size. Scaling a 15 px font atlas via GUI.matrix
// doubles the blur along with the glyphs on Unity 5. The mouse also stays in native pixels.
internal static class SomaPanelUnits
{
    internal static int Percent = 100;
    internal static int Px(float points) => Mathf.RoundToInt(points * (Percent * 0.01f));
    internal static int Points(float pixels) => Mathf.RoundToInt(pixels * 100f / Percent);

    internal static RectOffset Insets(int left, int right, int top, int bottom)
        => new RectOffset(Px(left), Px(right), Px(top), Px(bottom));
}

internal static class SomaPanelTheme
{
    internal static int BodySize => Px(15);
    internal static int HelpSize => Px(14);
    internal static int HeadingSize => Px(17);
    internal static float Row => Px(31);
    internal static readonly Color Window = new Color32(20, 28, 37, 255);
    internal static readonly Color Card = new Color32(28, 39, 50, 255);
    internal static readonly Color Panel = new Color32(42, 56, 70, 255);
    internal static readonly Color Border = new Color32(71, 90, 108, 255);
    internal static readonly Color Accent = new Color32(103, 232, 204, 255);
    internal static readonly Color Selected = new Color32(26, 82, 77, 255);
    internal static readonly Color Text = new Color32(239, 246, 250, 255);
    internal static readonly Color Muted = new Color32(181, 202, 218, 255);

    // All embedded pages use the active Soma skin. Keep the visual rail aligned with the hit area.
    internal static float Slider(Rect bounds, float value, float min, float max)
    {
        GUIStyle track = GUI.skin.horizontalSlider;
        GUIStyle thumb = GUI.skin.horizontalSliderThumb;
        if (Event.current.type == EventType.Repaint)
        {
            float inset = thumb.fixedWidth * 0.5f;
            Rect rail = new Rect(bounds.x + inset, bounds.center.y - Px(5) * 0.5f,
                Mathf.Max(0f, bounds.width - 2f * inset), Px(5));
            GUI.DrawTexture(rail, track.normal.background);
            rail.width *= Mathf.InverseLerp(min, max, value);
            if (rail.width > 0f) GUI.DrawTexture(rail, track.onNormal.background);
        }
        bounds.y = bounds.center.y - thumb.fixedHeight * 0.5f;
        bounds.height = thumb.fixedHeight;
        return GUI.HorizontalSlider(bounds, value, min, max, GUIStyle.none, thumb);
    }

    internal static float Slider(float value, float min, float max)
    {
        return Slider(GUILayoutUtility.GetRect(Px(62), Row, GUILayout.ExpandWidth(true)), value, min, max);
    }
}

public partial class ThighPhysicsControllerPlugin
{
    private ConfigEntry<int> _panelWidth, _panelHeight, _panelScalePercent;
    private ConfigEntry<int> _sizeReferencePercent;
    private Rect _windowRect = new Rect(20f, 20f, SomaPanelScale.DefaultWidth, SomaPanelScale.DefaultHeight);
    private int _zoom = 100, _scaleLimit;
    private bool _panelMeasured;
    private bool _autoZoom;
    private float _viewWidth, _viewHeight;
    private ConfigEntry<PanelLanguage> _panelLanguage;
    private bool _languageMenu;
    private Font _panelFont;
    private readonly GUIContent _languageButton = new GUIContent();
    private readonly GUIContent _zoomOut = new GUIContent("−");
    private readonly GUIContent _zoomIn = new GUIContent("+");
    private readonly GUIContent _zoomButton = new GUIContent();
    private Vector2 _resizeStartMouse, _resizeStartSize;
    private int _resizeControl;
    private GUIStyle _resizeGrip;
    private GUIStyle _heading, _nav, _activeNav, _number, _scaleButton;
    private Texture2D _trackBase, _trackFill;
    private GUISkin _panelSkin;
    private GUIStyle _sectionHeading, _hint, _footer;
    private readonly List<Texture2D> _panelTextures = new List<Texture2D>();
    private GUIStyle _windowStyle;
    private void ReleasePanelStyles()
    {
        if (_panelSkin != null) UnityEngine.Object.Destroy(_panelSkin);
        if (_panelFont != null) UnityEngine.Object.Destroy(_panelFont);
        _panelFont = null;
        foreach (Texture2D texture in _panelTextures) UnityEngine.Object.Destroy(texture);
        _panelTextures.Clear();
        _panelSkin = null;
        _windowStyle = null;
    }

    private static float ClampPanelSize(float value, int minimum, float available)
    {
        return Mathf.Clamp(value, Mathf.Min(minimum, available), available);
    }

    private static Rect ResizeGripRect(Rect panel)
    {
        return new Rect(panel.xMax - Px(104), panel.yMax - Px(41), Px(96), Px(33));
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
        _windowRect.width = ClampPanelSize(size.x, Px(SomaPanelScale.MinWidth), _viewWidth - _windowRect.x);
        _windowRect.height = ClampPanelSize(size.y, Px(SomaPanelScale.MinHeight), _viewHeight - _windowRect.y);
        if (e.rawType == EventType.MouseUp) FinishPanelResize();
        e.Use();
    }

    private void FinishPanelResize()
    {
        if (GUIUtility.hotControl == _resizeControl) GUIUtility.hotControl = 0;
        _resizeControl = 0;
        if (_windowRect.width == _resizeStartSize.x && _windowRect.height == _resizeStartSize.y) return;
        _sizeReferencePercent.Value = 100;
        _panelWidth.Value = Points(_windowRect.width);
        _panelHeight.Value = Points(_windowRect.height);
    }

    private void DrawResizeGrip()
    {
        Rect hit = ResizeGripRect(new Rect(0f, 0f, _windowRect.width, _windowRect.height));
        Rect face = new Rect(hit.x + Px(1), hit.y + Px(1), hit.width - Px(7), hit.height - Px(6));
        GUI.Box(face, SomaPanelText.Label("调整大小"), _resizeGrip);
        if (Event.current.type != EventType.Repaint) return;
        for (int row = 0; row < 3; row++)
            for (int col = 0; col <= row; col++)
                GUI.DrawTexture(new Rect(face.xMax - Px(6 + 4 * col), face.yMax - Px(13 - 4 * row),
                    Px(2), Px(2)), _trackFill);
    }

    // Nine-slice the corners once. The switch's fixed left slice holds its track and knob.
    private Texture2D PanelFill(Color color, int radius = 0, bool? toggle = null, bool glassRim = false)
    {
        radius = Px(radius);
        int width = toggle.HasValue ? Px(38) : 2 * radius + 1;
        int height = toggle.HasValue ? Px(28) : 2 * radius + 1;
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false, true) {
            hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
        };
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            Color pixel = color;
            if (toggle.HasValue)
            {
                float dy = y + 0.5f - height * 0.5f;
                float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - Px(17)) - Px(7));
                pixel.a *= Mathf.Clamp01(Px(10) - Mathf.Sqrt(dx * dx + dy * dy));
                dx = x + 0.5f - Px(toggle.Value ? 24 : 10);
                pixel = Color.Lerp(pixel, toggle.Value ? SomaPanelTheme.Window : SomaPanelTheme.Text,
                    Mathf.Clamp01(Px(7) - Mathf.Sqrt(dx * dx + dy * dy)));
            }
            else if (radius > 0)
            {
                float dx = x - radius, dy = y - radius;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                if (glassRim)
                {
                    float light = Mathf.Clamp01(.45f + (dy - dx) * .45f / radius);
                    float rim = Mathf.Clamp01(1f - (radius - distance) / Px(2));
                    pixel = Color.Lerp(pixel, Color.white, (.12f + .48f * light) * rim);
                }
                pixel.a *= Mathf.Clamp01(radius + 0.8f - distance);
            }
            texture.SetPixel(x, y, pixel);
        }
        texture.Apply(false, true);
        _panelTextures.Add(texture);
        return texture;
    }

    private static void Paint(GUIStyleState state, Texture2D background, Color text)
    {
        state.background = background;
        state.textColor = text;
    }

    private static void StyleStates(GUIStyle style, Texture2D normal, Texture2D hover,
        Texture2D selected, Color text, Color strong)
    {
        Paint(style.normal, normal, text);
        Paint(style.hover, hover, SomaPanelTheme.Text);
        Paint(style.active, selected, strong);
        Paint(style.focused, normal, text);
        Paint(style.onNormal, selected, strong);
        Paint(style.onHover, selected, strong);
        Paint(style.onActive, selected, strong);
        Paint(style.onFocused, selected, strong);
    }

    private void PreparePanelStyles()
    {
        _panelSkin = UnityEngine.Object.Instantiate(GUI.skin);
        _panelSkin.hideFlags = HideFlags.HideAndDontSave;
        // Use the selected script first, with fallbacks for language names and character names.
        string primary = Current == PanelLanguage.Korean ? "Malgun Gothic" :
            Current == PanelLanguage.Japanese ? "Yu Gothic" :
            Current == PanelLanguage.English ? "Segoe UI" : "Microsoft YaHei";
        _panelFont = Font.CreateDynamicFontFromOSFont(new[] {
            primary, "Microsoft YaHei", "Yu Gothic", "MS Gothic", "Malgun Gothic",
            "Noto Sans CJK SC", "Noto Sans CJK JP", "Noto Sans CJK KR", "Arial"
        }, SomaPanelTheme.BodySize);
        if (_panelFont != null) _panelSkin.font = _panelFont;
        Color text = SomaPanelTheme.Text, muted = SomaPanelTheme.Muted;
        Color accent = SomaPanelTheme.Accent, ink = SomaPanelTheme.Window;
        // A translucent theme must not leak unblurred scene details through the glass.
        ink.a = 1f;
        Texture2D surface = PanelFill(ink, 12, glassRim: true), card = PanelFill(SomaPanelTheme.Card, 6);
        Texture2D tile = PanelFill(SomaPanelTheme.Panel, 5), highlight = PanelFill(SomaPanelTheme.Selected, 5);
        Texture2D hover = PanelFill(SomaPanelTheme.Border, 5), selected = PanelFill(accent, 5);
        _trackBase = PanelFill(SomaPanelTheme.Border);
        _trackFill = PanelFill(accent);
        _windowStyle = new GUIStyle {
            border = Insets(12, 12, 12, 12), padding = Insets(14, 14, 10, 58)
        };
        StyleStates(_windowStyle, surface, surface, surface, text, text);
        _panelSkin.label = new GUIStyle(_panelSkin.label) {
            fontSize = SomaPanelTheme.BodySize, alignment = TextAnchor.MiddleLeft,
            padding = Insets(2, 2, 4, 4), margin = Insets(2, 2, 3, 3)
        };
        StyleStates(_panelSkin.label, null, null, null, text, text);
        _heading = new GUIStyle(_panelSkin.label) { fontSize = Px(21), fontStyle = FontStyle.Bold, wordWrap = false };
        _heading.normal.textColor = accent;
        _sectionHeading = new GUIStyle(_panelSkin.label) { fontSize = SomaPanelTheme.HeadingSize, fontStyle = FontStyle.Bold };
        _sectionHeading.normal.textColor = accent;
        _hint = new GUIStyle(_panelSkin.label) { fontSize = SomaPanelTheme.HelpSize, wordWrap = true };
        _hint.normal.textColor = muted;
        _footer = new GUIStyle(_hint) { padding = Insets(0, 0, 0, 0) };
        _nav = new GUIStyle {
            fontSize = SomaPanelTheme.BodySize, alignment = TextAnchor.MiddleCenter, fixedHeight = Px(33),
            border = Insets(5, 5, 5, 5), margin = Insets(3, 3, 3, 3),
            padding = Insets(6, 6, 3, 3), stretchWidth = true, clipping = TextClipping.Clip
        };
        StyleStates(_nav, tile, hover, selected, text, ink);
        _activeNav = new GUIStyle(_nav) { fontStyle = FontStyle.Bold };
        StyleStates(_activeNav, selected, selected, selected, ink, ink);
        _activeNav.hover.textColor = ink;
        _scaleButton = new GUIStyle(_nav) { fontSize = SomaPanelTheme.HelpSize };
        StyleStates(_scaleButton, card, highlight, selected, accent, ink);
        _panelSkin.button = new GUIStyle(_nav) {
            fixedHeight = Px(0), padding = Insets(8, 8, 6, 6)
        };
        _panelSkin.box = new GUIStyle(_panelSkin.label) {
            border = Insets(6, 6, 6, 6), padding = Insets(10, 10, 8, 8)
        };
        StyleStates(_panelSkin.box, card, card, card, text, text);
        _panelSkin.textField = new GUIStyle(_panelSkin.textField) {
            fontSize = SomaPanelTheme.BodySize, alignment = TextAnchor.MiddleLeft,
            padding = Insets(8, 8, 4, 4), border = Insets(5, 5, 5, 5),
            margin = Insets(3, 3, 3, 3), fixedHeight = SomaPanelTheme.Row
        };
        StyleStates(_panelSkin.textField, tile, hover, highlight, text, accent);
        Paint(_panelSkin.textField.focused, highlight, text);
        _number = new GUIStyle(_panelSkin.textField) { alignment = TextAnchor.MiddleRight };
        _panelSkin.settings.cursorColor = accent;
        _panelSkin.settings.selectionColor = SomaPanelTheme.Selected;
        _panelSkin.toggle = new GUIStyle(_panelSkin.label) {
            border = Insets(37, 0, 13, 13), padding = Insets(42, 0, 5, 5),
            margin = Insets(2, 3, 3, 3), wordWrap = true
        };
        StyleStates(_panelSkin.toggle, PanelFill(SomaPanelTheme.Border, 0, false),
            PanelFill(muted, 0, false), PanelFill(accent, 0, true), text, text);
        _panelSkin.toggle.hover.textColor = _panelSkin.toggle.onHover.textColor = accent;
        _resizeGrip = new GUIStyle(_scaleButton) {
            alignment = TextAnchor.MiddleLeft, fixedHeight = Px(0),
            padding = Insets(8, 16, 0, 0)
        };
        _panelSkin.horizontalSlider = new GUIStyle();
        _panelSkin.horizontalSlider.normal.background = _trackBase;
        _panelSkin.horizontalSlider.onNormal.background = _trackFill;
        _panelSkin.horizontalSliderThumb = new GUIStyle { fixedWidth = Px(18), fixedHeight = Px(18) };
        StyleStates(_panelSkin.horizontalSliderThumb, PanelFill(accent, 9), PanelFill(text, 9),
            PanelFill(text, 9), text, text);
        _panelSkin.verticalScrollbar = new GUIStyle {
            fixedWidth = Px(14), margin = Insets(6, 0, 2, 2), border = Insets(5, 5, 5, 5)
        };
        _panelSkin.verticalScrollbarThumb = new GUIStyle {
            fixedWidth = Px(14), border = Insets(5, 5, 5, 5)
        };
        _panelSkin.verticalScrollbarUpButton = new GUIStyle();
        _panelSkin.verticalScrollbarDownButton = new GUIStyle();
        StyleStates(_panelSkin.verticalScrollbar, tile, tile, tile, muted, muted);
        StyleStates(_panelSkin.verticalScrollbarThumb, hover, selected, selected, muted, muted);
        _panelSkin.horizontalScrollbar = new GUIStyle(_panelSkin.verticalScrollbar) {
            fixedHeight = Px(14), fixedWidth = Px(0), margin = Insets(2, 2, 6, 0)
        };
        _panelSkin.horizontalScrollbarThumb = new GUIStyle(_panelSkin.verticalScrollbarThumb) {
            fixedWidth = Px(0), fixedHeight = Px(14)
        };
        _panelSkin.horizontalScrollbarLeftButton = new GUIStyle();
        _panelSkin.horizontalScrollbarRightButton = new GUIStyle();
    }

    // Apply changes on Layout so all subsequent IMGUI events use the same labels and sizes.
    private void UpdatePanelLanguage()
    {
        PanelLanguage language = ResolveLanguage(_panelLanguage.Value);
        if (_panelMeasured && Current == language) return;
        bool defaultName = _presetName == null || _presetName == Tr("我的预设.xml");
        Current = language;
        if (defaultName) _presetName = Tr("我的预设.xml");
        _languageButton.text = Names[(int)Current] + "  ▾";
        _languageButton.tooltip = Tr("切换界面语言，自动记住选择。");
        _zoomOut.tooltip = Tr("缩小整个面板，包括文字和控件。");
        _zoomIn.tooltip = Tr("放大整个面板，包括文字和控件。");
        _zoomButton.tooltip = Tr("点击恢复自动缩放。4K 自动使用 200%，手动倍率会单独保存。");
        _feedbackUntil = 0f;
        SomaPanelText.ClearCache();
        ReleasePanelStyles();
        _panelMeasured = false;
    }

    private void DrawLanguages()
    {
        GUILayout.BeginHorizontal();
        GUILayout.Label(Tr("界面语言"), _hint, GUILayout.Width(Px(88f)));
        for (int i = 0; i < Names.Length; i++)
        {
            if (GUILayout.Button(Names[i], i == (int)Current ? _activeNav : _nav))
            {
                _panelLanguage.Value = (PanelLanguage)i;
                _languageMenu = false;
                GUI.FocusControl("");
            }
        }
        GUILayout.EndHorizontal();
    }

    private void DrawPanelTitle(string title)
    {
        GUILayout.Label(title, _heading);
        GUILayout.FlexibleSpace();
        if (GUILayout.Button(_languageButton, _scaleButton, GUILayout.Width(Px(100f))))
            _languageMenu = !_languageMenu;
        bool enabled = GUI.enabled;
        GUI.enabled = enabled && _zoom > SomaPanelScale.MinPercent;
        if (GUILayout.Button(_zoomOut, _nav, GUILayout.Width(Px(34f))))
            _panelScalePercent.Value = SomaPanelScale.Step(_zoom, -1, _scaleLimit);
        GUI.enabled = enabled;
        if (GUILayout.Button(_zoomButton, _scaleButton, GUILayout.Width(Px(100f))))
            _panelScalePercent.Value = 0;
        GUI.enabled = enabled && _zoom < _scaleLimit;
        if (GUILayout.Button(_zoomIn, _nav, GUILayout.Width(Px(34f))))
            _panelScalePercent.Value = SomaPanelScale.Step(_zoom, 1, _scaleLimit);
        GUI.enabled = enabled;
        GUILayout.Space(Px(9f));
    }
}
