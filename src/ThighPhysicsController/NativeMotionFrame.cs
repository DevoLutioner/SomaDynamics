using System;
using System.Collections.Generic;
using UnityEngine;

namespace ThighPhysicsController;

internal sealed class NativeMotionFrame
{
    internal int Remaining;
    internal float MotionDrive = 1f;
    private Quaternion _previousSample;
    private Transform _root;
    private Quaternion _lastRotation;
    private Quaternion _startRotation, _endRotation, _previousMap;
    private Vector3 _start, _end, _previousOrigin;
    private Vector3 _previousVelocity, _curve;
    private float _previousDt;
    private int _steps;

    internal void Begin(DynamicBone_Ver02 target, float dt, float pending, Vector3 previousPosition)
    {
        Remaining = 0;
        Transform root = target.Root;
        if (root == null) { _root = null; return; }
        Quaternion rotation = root.rotation;
        bool continuous = root == _root;
        _root = root;
        _startRotation = _lastRotation;
        _lastRotation = rotation;
        if (!FleshValue.IsFinite(dt) || dt <= 0f || dt > FleshSimulationFrame.MaxDuration ||
            !FleshValue.IsFinite(pending) || !FleshValue.IsFinite(target.UpdateRate) || target.UpdateRate <= 0f ||
            FleshSafetyGuard.IsBadQuat(rotation) || FleshSafetyGuard.IsNan(previousPosition) || FleshSafetyGuard.IsNan(root.position))
        {
            _previousDt = 0f;
            return;
        }
        _start = previousPosition;
        _end = root.position;
        Vector3 velocity = (_end - _start) / dt;
        // Reconstruct a smooth segment from consecutive interval velocities.
        // Both endpoints stay on the animation and the curvature is bounded
        // near an abrupt reversal or a freshly sampled pose.
        _curve = continuous && _previousDt > 0f ? Vector3.ClampMagnitude(
            (velocity - _previousVelocity) * (dt * dt / (dt + _previousDt)), 0.04f) : Vector3.zero;
        _previousVelocity = velocity;
        _previousDt = dt;
        if (!continuous) return;
        float interval = 1f / target.UpdateRate;
        float elapsed = pending + dt;
        // At high render rates the game runs SkipUpdateParticles between ticks.
        // It still carries the root motion, so it needs the same input scaling.
        // Use the game's subtraction order, including the configured loop cap.
        _steps = 0;
        while (elapsed >= interval && _steps < target.HeavyLoopMaxCount && _steps < 26)
        {
            elapsed -= interval;
            _steps++;
        }
        float distanceSquared = (_end - _start).sqrMagnitude;
        float angle = Quaternion.Angle(rotation, _startRotation);
        if (distanceSquared > 0.25f || angle > 90f) { _previousDt = 0f; return; }
        if (_steps >= 26 || (distanceSquared <= 1e-14f && angle <= 0.001f)) return;
        if (_steps <= 1 && MotionDrive == 1f) return;
        _steps = Math.Max(1, _steps);
        Remaining = _steps;
        _endRotation = rotation;
        _previousSample = _startRotation;
        _previousMap = Quaternion.identity;
        _previousOrigin = _start;
    }

    internal void Step(List<DynamicBone_Ver02.Particle> particles, ref Vector3 objectMove)
    {
        Remaining--;
        float fraction = (_steps - Remaining) / (float)_steps;
        Vector3 origin = Vector3.Lerp(_start, _end, fraction) + _curve * (fraction * (fraction - 1f));
        Quaternion sample = Remaining == 0 ? _endRotation : Quaternion.Slerp(_startRotation, _endRotation, fraction);
        Quaternion map = Remaining == 0 ? Quaternion.identity : _endRotation * Quaternion.Inverse(sample);
        Quaternion change = map * Quaternion.Inverse(_previousMap);
        Vector3 oldOrigin = Remaining == _steps - 1 ? origin :
            _end + _previousMap * (origin - _previousOrigin);
        objectMove = map * (origin - _previousOrigin);
        Quaternion turn = _endRotation * Quaternion.Inverse(map * _previousSample);
        Vector3 previousRoot = _end - objectMove;
        for (int i = 0; i < particles.Count; i++)
        {
            DynamicBone_Ver02.Particle p = particles[i];
            if (_steps > 1)
            {
                p.Position = _end + change * (p.Position - oldOrigin);
                p.PrevPosition = _end + change * (p.PrevPosition - oldOrigin);
            }
            if (MotionDrive != 1f && p.ParentIndex >= 0)
            {
                // Carry both samples equally. The native step already carries Inert
                // of translation; the residual translation and rotation drive lag.
                Vector3 radius = p.Position - previousRoot;
                Vector3 correction = (objectMove * (1f - p.Inert) + (turn * radius - radius)) * (1f - MotionDrive);
                p.Position += correction;
                p.PrevPosition += correction;
            }
        }
        _previousSample = sample;
        _previousMap = map;
        _previousOrigin = origin;
    }
}
