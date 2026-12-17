using System;
using UnityEngine;

namespace ThighPhysicsController;

// Actual pre/post local values survive solver switches and a particle reset.
// A rig editor can own one translation axis without owning the other two.
internal struct FleshLocalLayer
{
    private Transform _parent;
    private Vector3 _input, _output;
    private Quaternion _rotation, _written;
    private bool _active;

    internal void Record(Transform bone, Transform parent, Vector3 input, Quaternion rotation)
    {
        _parent = parent;
        _input = input;
        _rotation = rotation;
        _output = bone.localPosition;
        _written = bone.localRotation;
        _active = true;
    }

    internal Vector3 InputPosition(Transform bone, Vector3 live)
    {
        if (!_active || bone.parent != _parent) return live;
        // Check individual axes against the values actually read back from Unity.
        // A sub-millimetre edit on one axis must not absorb the other two.
        return new Vector3(live.x == _output.x ? _input.x : live.x,
            live.y == _output.y ? _input.y : live.y, live.z == _output.z ? _input.z : live.z);
    }

    internal Quaternion InputRotation(Transform bone, Quaternion live)
    {
        return _active && bone.parent == _parent && SameRotation(live, _written) ? _rotation : live;
    }

    internal void Release(Transform bone)
    {
        if (!_active) return;
        if (bone)
        {
            Vector3 live = bone.localPosition;
            Vector3 clean = InputPosition(bone, live);
            if ((clean - live).sqrMagnitude > 0f) bone.localPosition = clean;
            Quaternion rotation = bone.localRotation;
            Quaternion basis = InputRotation(bone, rotation);
            if (basis.x != rotation.x || basis.y != rotation.y || basis.z != rotation.z || basis.w != rotation.w)
                bone.localRotation = basis;
        }
        _active = false;
    }

    internal static bool SameRotation(Quaternion a, Quaternion b)
    {
        float sign = a.x*b.x + a.y*b.y + a.z*b.z + a.w*b.w < 0f ? -1f : 1f;
        return Math.Abs(a.x - b.x*sign) < .000001f && Math.Abs(a.y - b.y*sign) < .000001f &&
               Math.Abs(a.z - b.z*sign) < .000001f && Math.Abs(a.w - b.w*sign) < .000001f;
    }
}
