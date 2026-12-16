using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

namespace ThighPhysicsController;

/// <summary>Optional, read-only Studio floor queries. Call from the Unity thread after Awake.</summary>
public static class SomaGround
{
    private const string Provider = "local.kk.studioautoground";
    private delegate bool Query(Vector3 point, float maxUp, float maxDown, out RaycastHit hit);
    private static Query _query;
    private static bool _resolved;

    /// <summary>Find support in the world-space window around point. Ignore hit on a miss.</summary>
    public static bool TryGetGround(Vector3 point, float maxUp, float maxDown, out RaycastHit hit)
    {
        try
        {
            // An early caller must not permanently cache a missing plugin during startup.
            if (!_resolved && Chainloader.PluginInfos.TryGetValue(Provider, out var plugin) && plugin.Instance)
            {
                _resolved = true;
                _query = Bind(plugin.Instance.GetType().Assembly);
            }

            if (_query != null && _query(point, maxUp, maxDown, out hit))
                return true;
        }
        catch (Exception)
        {
            // Keep a broken optional provider out of the caller's physics path.
            _query = null;
            _resolved = true;
        }

        hit = default(RaycastHit);
        return false;
    }

    private static Query Bind(Assembly provider)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.Public;
        var api = provider.GetType("StudioAutoGround.GroundApi");
        var version = api?.GetField("ApiVersion", flags);
        if (version == null || !version.IsLiteral || !Equals(version.GetValue(null), 1))
            return null;

        var method = api.GetMethod("TryGetGround", flags, null,
            new[] { typeof(Vector3), typeof(float), typeof(float), typeof(RaycastHit).MakeByRefType() }, null);
        return method == null ? null : (Query)Delegate.CreateDelegate(typeof(Query), method);
    }
}
