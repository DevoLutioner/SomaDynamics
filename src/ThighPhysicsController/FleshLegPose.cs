using System;
using UnityEngine;

namespace ThighPhysicsController;

// One immutable set of joint references per side. These are animation joints,
// never a cf_s_* being driven by Soma or a rig plugin's temporary helper.
internal sealed class FleshLegPose
{
    private readonly Transform _hip, _knee, _ankle;
    private Vector3 _upper, _lower;
    private float _length, _flex;
    private bool _sampled;
    internal bool Discontinuous;
    internal bool Moving;

    internal FleshLegPose(Transform hip, Transform knee, Transform ankle)
    {
        _hip = hip;
        _knee = knee;
        _ankle = ankle;
    }

    internal void Sample()
    {
        Moving = Discontinuous = false;
        _flex = 0f;
        if (!_hip || !_knee || !_ankle) { _sampled = false; return; }

        Vector3 center = _knee.position;
        Vector3 u = center - _hip.position;
        Vector3 l = _ankle.position - center;
        float a = u.magnitude, b = l.magnitude;
        if (!(a > 1e-5f && b > 1e-5f) || !FleshValue.IsFinite(a + b))
        {
            _sampled = false;
            return;
        }
        u /= a;
        l /= b;
        if (_sampled)
        {
            float alignment = Mathf.Min(Vector3.Dot(_upper, u), Vector3.Dot(_lower, l));
            // Last-frame swing above 35 degrees is a discontinuity, not a kick.
            Discontinuous = alignment < .819152f;
            Moving = alignment < .999981f;
        }
        _sampled = true;
        _length = Mathf.Min(a, b);
        _upper = u;
        _lower = l;
        // Smoothly engage from 45 to 115 degrees, in the actor's actual
        // bend plane (also for mirrored, rolled and non-uniformly scaled legs).
        float f = Mathf.Clamp01((.707107f - Vector3.Dot(u, l)) / 1.129725f);
        _flex = f * f * (3f - 2f * f);
    }

    internal Vector3 Protect(Vector3 worldDelta, int index)
    {
        if (_flex <= 0f || index == 0) return worldDelta;
        Vector3 axis = index == 3 ? _lower : _upper;
        Vector3 axial = axis * Vector3.Dot(worldDelta, axis);
        float envelope = _length * (index == 1 ? .014f : index == 2 ? .0045f : .006f);
        // Keep most of the transverse spring. Axial motion closes the crease
        // and gets a much smaller share of the available travel.
        Vector3 radial = Vector3.ClampMagnitude(worldDelta - axial, envelope);
        Vector3 guarded = radial + Vector3.ClampMagnitude(axial, envelope * .25f);
        return Vector3.Lerp(worldDelta, guarded, _flex);
    }

    internal Quaternion ProtectRotation(Quaternion basis, Quaternion output, int index)
    {
        if (_flex <= 0f || index == 0) return output;
        float degrees = Quaternion.Angle(basis, output);
        float cap = index == 1 ? 2.5f : 1f;
        return degrees <= cap ? output :
            Quaternion.Slerp(basis, output, Mathf.Lerp(1f, cap / degrees, _flex));
    }
}

// Actual pre/post local values survive solver switches and a particle reset.
// A rig editor can own one translation axis without owning the other two.
internal struct FleshLegLayer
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

    internal void Release(Transform bone)
    {
        if (!_active) return;
        _active = false;
        if (!bone || bone.parent != _parent) return;
        Vector3 live = bone.localPosition;
        // Local values are read back from Unity after the write. No world-space
        // round trip or millimetre-sized dead band for FK micro adjustments.
        Vector3 clean = new Vector3(live.x == _output.x ? _input.x : live.x,
            live.y == _output.y ? _input.y : live.y, live.z == _output.z ? _input.z : live.z);
        if ((clean - live).sqrMagnitude > 0f) bone.localPosition = clean;
        if (SameRotation(bone.localRotation, _written)) bone.localRotation = _rotation;
    }

    internal static bool SameRotation(Quaternion a, Quaternion b)
    {
        float sign = a.x*b.x + a.y*b.y + a.z*b.z + a.w*b.w < 0f ? -1f : 1f;
        return Math.Abs(a.x - b.x*sign) < .000001f && Math.Abs(a.y - b.y*sign) < .000001f &&
               Math.Abs(a.z - b.z*sign) < .000001f && Math.Abs(a.w - b.w*sign) < .000001f;
    }
}
