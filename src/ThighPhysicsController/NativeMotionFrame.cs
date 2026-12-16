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
    private NativeBodyParams _profile;
    private Quaternion _lastRotation;
    private Quaternion _startRotation, _endRotation, _previousMap;
    private Vector3 _start, _end, _previousOrigin;
    private Vector3 _previousVelocity, _curve;
    private float _previousDt;
    private int _steps;

    // Keep solved particle history separate from the presentation samples.
    // ApplyParticlesToTransforms still handles native crush and rotation.
    private Vector3[] _older, _prior, _current, _saved;
    private List<DynamicBone_Ver02.Particle> _presenting;
    private bool _ready, _hasTick, _hasSamples;
    private int _renderFrame;

    // Sliders and delayed clothing refreshes reapply the same live profile.
    // Keep its pose history, but never interpolate across outfit changes.
    internal void BindProfile(NativeBodyParams profile)
    {
        if (ReferenceEquals(_profile, profile)) return;
        _profile = profile;
        ClearPose();
    }

    internal void ClearPose()
    {
        Remaining = 0;
        _ready = _hasTick = _hasSamples = false;
        _previousDt = 0f;
        _root = null;
    }

    // Capture each completed physical tick, including multiple catch-up
    // steps in one render frame. Skipped frames reuse the last three samples.
    internal void Capture(List<DynamicBone_Ver02.Particle> particles)
    {
        if (!_ready || particles == null || particles.Count < 2 || particles[0] == null) return;
        int n = particles.Count;
        if (_current == null || _current.Length != n)
        {
            _current = new Vector3[n];
            _prior = new Vector3[n];
            _older = new Vector3[n];
            _saved = new Vector3[n];
            _hasSamples = false;
        }
        Vector3 origin = particles[0].Position;
        if (FleshSafetyGuard.IsNan(origin)) { _hasSamples = false; return; }
        for (int i = 1; i < n; ++i)
            if (particles[i] == null || FleshSafetyGuard.IsNan(particles[i].Position))
            {
                _hasSamples = false;
                return;
            }
        Quaternion inverse = Quaternion.Inverse(_lastRotation);
        for (int i = 1; i < n; ++i)
        {
            Vector3 sample = inverse * (particles[i].Position - origin);
            _older[i] = _hasSamples ? _prior[i] : sample;
            _prior[i] = _hasSamples ? _current[i] : sample;
            _current[i] = sample;
        }
        _hasSamples = true;
    }

    internal void Present(List<DynamicBone_Ver02.Particle> particles, float alpha)
    {
        if (!_ready || _presenting != null || particles == null || particles.Count < 2 ||
            particles[0] == null || !FleshValue.IsFinite(alpha)) return;
        int n = particles.Count;
        if (!_hasSamples || _current.Length != n) Capture(particles);
        if (!_hasSamples) return;
        Vector3 origin = particles[0].Position;
        if (FleshSafetyGuard.IsNan(origin)) return;
        for (int i = 1; i < n; ++i)
            if (particles[i] == null) { _hasSamples = false; return; }
        alpha = Mathf.Clamp01(alpha);
        float past = 0.5f * (1f - alpha) * (1f - alpha);
        float next = 0.5f * alpha * alpha;
        _presenting = particles;
        for (int i = 1; i < n; ++i)
        {
            var p = particles[i];
            _saved[i] = p.Position;
            Vector3 offset = _older[i] * past + _prior[i] * (1f - past - next) + _current[i] * next;
            p.Position = origin + _lastRotation * offset;
        }
    }

    internal void RestoreSimulation()
    {
        if (_presenting == null) return;
        for (int i = 1; i < _presenting.Count; ++i)
            _presenting[i].Position = _saved[i];
        _presenting = null;
    }

    internal void Begin(DynamicBone_Ver02 target, float dt, float pending, Vector3 previousPosition)
    {
        Remaining = 0;
        if (Time.frameCount != _renderFrame && Time.frameCount != _renderFrame + 1) ClearPose();
        _renderFrame = Time.frameCount;
        _ready = false;
        Transform root = target.Root;
        if (root == null) { ClearPose(); return; }
        Quaternion rotation = root.rotation;
        bool continuous = root == _root;
        _root = root;
        _startRotation = _lastRotation;
        _lastRotation = rotation;
        if (!FleshValue.IsFinite(dt) || dt <= 0f || dt > FleshSimulationFrame.MaxDuration ||
            !FleshValue.IsFinite(pending) || !FleshValue.IsFinite(target.UpdateRate) || target.UpdateRate <= 0f ||
            FleshSafetyGuard.IsBadQuat(rotation) || FleshSafetyGuard.IsNan(previousPosition) || FleshSafetyGuard.IsNan(root.position))
        {
            ClearPose();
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
        if (!continuous) { _hasSamples = false; return; }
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
        if (distanceSquared > 0.25f || angle > 90f) { ClearPose(); return; }
        _hasTick = _steps > 0;
        _ready = _steps < 26;
        if (_steps >= 26 || (distanceSquared <= 1e-14f && angle <= 0.001f)) return;
        if (_steps <= 1 && MotionDrive == 1f) return;
        _steps = Math.Max(1, _steps);
        Remaining = _steps;
        _endRotation = rotation;
        _previousSample = _startRotation;
        _previousMap = Quaternion.identity;
        _previousOrigin = _start;
    }

    internal bool CarryBetweenTicks(List<DynamicBone_Ver02.Particle> particles, Vector3 move, Vector3 root)
    {
        if (!_ready || _hasTick || FleshSafetyGuard.IsNan(root) || FleshSafetyGuard.IsNan(move)) return false;
        for (int i = 0; i < particles.Count; i++)
            if (particles[i] == null) return false;
        if (Remaining > 0) Step(particles, ref move);
        var anchor = particles[0];
        anchor.PrevPosition = anchor.Position;
        anchor.Position = root;
        for (int i = 1; i < particles.Count; ++i)
        {
            var p = particles[i];
            Vector3 carry = move * p.Inert;
            p.Position += carry;
            p.PrevPosition += carry;
        }
        return true;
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
