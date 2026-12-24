using System;
using BepInEx.Bootstrap;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ThighPhysicsController;

// StudioDesign/UIBus already renders frosted GUI.Window backgrounds when a
// shared surface is available. Standalone builds only capture while visible.
internal sealed class SomaPanelGlass
{
    private delegate T Read<T>();
    private Read<Texture> _shared;
    private Read<bool> _active, _windows;
    private bool _connected, _failed;
    private Camera _camera;
    private CommandBuffer _pass;
    private Material _horizontal, _vertical, _surface;
    private RenderTexture _blur, _scratch;
    private const CameraEvent Capture = CameraEvent.AfterImageEffects;

    private void Connect()
    {
        _connected = true;
        if (!Chainloader.PluginInfos.TryGetValue("local.kk.studiouibus", out var plugin) || !plugin.Instance)
            return;
        var hub = plugin.Instance.GetType().Assembly.GetType("StudioUIBus.StudioUIHub");
        if (hub == null) return;
        Read<T> Getter<T>(string name)
        {
            var method = hub.GetMethod("get_" + name, Type.EmptyTypes);
            return method == null ? null : (Read<T>)Delegate.CreateDelegate(typeof(Read<T>), method, false);
        }
        _shared = Getter<Texture>("SharedGlassTexture");
        _active = Getter<bool>("LiquidGlassActive");
        _windows = Getter<bool>("GlassPluginWindows");
    }

    internal void Update(bool visible)
    {
        if (_failed) return;
        if (!visible)
        {
            if (_pass != null) Release();
            return;
        }
        try
        {
            if (!_connected) Connect();
            // The bus owns both the global opt-out and shared-window drawing.
            if (_windows != null && (!_windows() || (_active != null && _active() && _shared != null && _shared())))
            {
                if (_pass != null) Release();
                return;
            }
            Camera camera;
            if (Studio.Studio.IsInstance())
            {
                var control = Studio.Studio.Instance.cameraCtrl;
                camera = control == null ? null : control.mainCmaera;
            }
            else camera = _camera && _camera.isActiveAndEnabled ? _camera : Camera.main;
            if (!camera || !camera.isActiveAndEnabled || camera.targetTexture ||
                camera.pixelWidth != Screen.width || camera.pixelHeight != Screen.height)
            {
                if (_pass != null) Release();
                return;
            }
            int w = Mathf.Clamp(Screen.width / 4, 128, 640);
            int h = Mathf.Max(72, w * Screen.height / Screen.width);
            if (_camera == camera && _blur && _blur.width == w && _blur.height == h && _blur.IsCreated()) return;
            Release();
            var shader = Shader.Find("Hidden/SeparableBlur");
            if (!shader || !shader.isSupported) shader = Shader.Find("Hidden/SeparableBlurPlus");
            var surface = Shader.Find("Sprites/Default");
            if (!shader || !shader.isSupported || !surface || !surface.isSupported)
                throw new InvalidOperationException("No supported blur or surface shader");

            _blur = Target(w, h);
            _scratch = Target(w, h);
            _horizontal = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _vertical = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            _horizontal.SetVector("offsets", new Vector4(1.6f / w, 0, 0, 0));
            _vertical.SetVector("offsets", new Vector4(0, 1.6f / h, 0, 0));
            _surface = new Material(surface) { hideFlags = HideFlags.HideAndDontSave, mainTexture = _blur };
            _pass = new CommandBuffer { name = "Soma panel Gaussian blur" };
            _pass.Blit(BuiltinRenderTextureType.CurrentActive, _blur);
            for (int i = 0; i < 2; i++)
            {
                _pass.Blit(_blur, _scratch, _horizontal, 0);
                _pass.Blit(_scratch, _blur, _vertical, 0);
            }
            _pass.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
            _camera = camera;
            camera.AddCommandBuffer(Capture, _pass);
        }
        catch (Exception ex)
        {
            _failed = true;
            Release();
            ThighPhysicsControllerPlugin.LogRuntime("Soma panel blur unavailable: " + ex.Message);
        }
    }

    private static RenderTexture Target(int width, int height)
    {
        var rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32) {
            hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        if (rt.Create()) return rt;
        Object.Destroy(rt);
        throw new InvalidOperationException("Cannot create blur target");
    }

    internal void Release()
    {
        if (_camera && _pass != null) _camera.RemoveCommandBuffer(Capture, _pass);
        _camera = null;
        _pass?.Release();
        _pass = null;
        Object.Destroy(_horizontal);
        Object.Destroy(_vertical);
        Object.Destroy(_surface);
        Object.Destroy(_scratch);
        Object.Destroy(_blur);
        _horizontal = _vertical = _surface = null;
        _scratch = _blur = null;
    }

    // A narrow curved rim samples further inward than the centre. Draw in
    // window coordinates so controls and text never pass through the blur.
    internal void Draw(Rect window, float radius)
    {
        if (Event.current.type != EventType.Repaint || !_camera || !_surface || !_surface.SetPass(0)) return;
        Vector2 origin = GUIUtility.GUIToScreenPoint(Vector2.zero);
        var centre = new Vector2(window.width * .5f, window.height * .5f);
        float sx = 1f / Screen.width, sy = 1f / Screen.height;
        void Vertex(Vector2 point, Vector2 offset, float opacity)
        {
            GL.Color(new Color(1f, 1f, 1f, opacity));
            GL.TexCoord2((origin.x + point.x + offset.x) * sx, 1f - (origin.y + point.y + offset.y) * sy);
            GL.Vertex3(point.x, point.y, 0);
        }
        GL.Begin(GL.TRIANGLES);
        try
        {
            Vector2 last = Vector2.zero, lastInner = Vector2.zero, lastShift = Vector2.zero;
            const int steps = 8;
            for (int i = 0; i <= 4 * (steps + 1); i++)
            {
                int corner = i / (steps + 1) % 4;
                float angle = (corner + (i % (steps + 1)) / (float)steps) * Mathf.PI * .5f;
                var normal = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var pivot = new Vector2(corner == 0 || corner == 3 ? window.width - radius : radius,
                    corner < 2 ? window.height - radius : radius);
                Vector2 point = pivot + normal * radius;
                Vector2 inner = pivot + normal * (radius * .32f);
                Vector2 shift = normal * (-radius * .45f);
                if (i > 0)
                {
                    Vertex(centre, Vector2.zero, .17f);
                    Vertex(lastInner, Vector2.zero, .20f);
                    Vertex(inner, Vector2.zero, .20f);
                    Vertex(lastInner, Vector2.zero, .20f);
                    Vertex(last, lastShift, .41f);
                    Vertex(point, shift, .41f);
                    Vertex(lastInner, Vector2.zero, .20f);
                    Vertex(point, shift, .41f);
                    Vertex(inner, Vector2.zero, .20f);
                }
                last = point;
                lastInner = inner;
                lastShift = shift;
            }
        }
        finally { GL.End(); }
    }
}
