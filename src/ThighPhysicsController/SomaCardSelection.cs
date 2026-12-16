using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace ThighPhysicsController;

// No name fallback: generic Studio names and same-name custom characters are common.
// KK omits the source PNG on scene save. Use the card's custom and parameter blocks,
// excluding coordinates, pose, live status and extended plugin data. Compute once on reload.
internal sealed class SomaCardSelection
{
    private ThighController _current;
    private bool _manual;

    internal static string Fingerprint(ChaFile file)
    {
        if (file == null || file.parameter == null) return "";
        try
        {
            byte[] appearance = file.GetCustomBytes();
            byte[] identity = file.GetParameterBytes();
            if (appearance == null || appearance.Length == 0 || identity == null || identity.Length == 0) return "";
            using (var hash = SHA256.Create())
            {
                var faces = hash.ComputeHash(appearance);
                var names = hash.ComputeHash(identity);
                return "studio:" + file.parameter.sex + ":" + Convert.ToBase64String(faces) + Convert.ToBase64String(names);
            }
        }
        catch (Exception e)
        {
            ThighPhysicsControllerPlugin.LogRuntime("Soma card matching unavailable: " + e.GetType().Name);
            return "";
        }
    }

    internal void Choose(ThighController actor)
    {
        _current = actor;
        _manual = actor != null;
    }

    internal ThighController Resolve(List<ThighController> roster)
    {
        if (_current == null || !roster.Contains(_current)) Choose(null);
        if (_current != null && (_manual || _current.IsFemale)) return _current;
        foreach (var actor in roster)
        {
            if (actor == null) continue;
            if (_current == null) _current = actor;
            if (actor.IsFemale) { _current = actor; break; }
        }
        return _current;
    }

    internal static int Count(List<ThighController> roster, ThighController selected)
    {
        if (ReferenceEquals(selected,null)) return 0;
        int count = 1;
        foreach (var actor in roster)
            if (actor != null && actor != selected && selected.SameCard(actor)) count++;
        return count;
    }
}
