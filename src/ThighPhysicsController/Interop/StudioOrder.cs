using System;
using BepInEx.Bootstrap;

namespace ThighPhysicsController;

// The bone trajectory already includes collisions. Only query the phase and
// the current driver, so the same momentum is never applied twice.
internal static class StudioOrder
{
#if SOMA_KK
    private delegate void PreparePhase();
    private delegate int ReadDriver(int instanceId);
    private static PreparePhase _prepare;
    private static ReadDriver _driver;
#endif

    internal static void Connect()
    {
#if SOMA_KK
        if (!Chainloader.PluginInfos.ContainsKey("local.kk.studiocoordinator")) return;
        var hub = Type.GetType("StudioCoordinator.Hub, KK_StudioCoordinator", false);
        if (hub == null) return;
        var phase = hub.GetMethod("BeforeTissue", Type.EmptyTypes);
        var read = hub.GetMethod("Driver", new[] { typeof(int) });
        if (phase != null) _prepare = (PreparePhase)Delegate.CreateDelegate(typeof(PreparePhase), phase, false);
        if (read != null) _driver = (ReadDriver)Delegate.CreateDelegate(typeof(ReadDriver), read, false);
#endif
    }

    internal static void Prepare()
    {
#if SOMA_KK
        _prepare?.Invoke();
#endif
    }

    internal static bool Timeline(ChaControl actor, bool fallback)
    {
#if SOMA_KK
        if (_driver != null && actor)
        {
            int mode = _driver(actor.GetInstanceID());
            // Preserve the constraint bridge for indirect tracks on props.
            if (mode == 5 || mode == 4) return false;
            return mode == 3 || fallback;
        }
#endif
        return fallback;
    }
}
