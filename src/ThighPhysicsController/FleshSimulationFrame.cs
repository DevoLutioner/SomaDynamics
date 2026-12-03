using System;
using UnityEngine;

namespace ThighPhysicsController;

// Each character samples animation once per rendered frame. Both solvers sample
// that segment at the same 60 Hz instants and interpolate completed offsets for display.
internal struct FleshSimulationFrame
{
    public const float Step = 1f / 60f;
    public const int MaxSteps = 12;
    public const float MaxDuration = MaxSteps * Step;
    public readonly int Count;
    public readonly float Alpha;
    private readonly float _first;
    private readonly float _duration;

    public FleshSimulationFrame(float duration, ref double remainder)
    {
        _duration = duration;
        _first = (float)(1d / 60d - remainder);
        double elapsed = remainder + duration;
        Count = (int)Math.Floor(elapsed * 60d + 1e-6);
        remainder = Math.Max(0d, elapsed - Count / 60d);
        Alpha = (float)(remainder * 60d);
    }

    // A brief change in velocity can fall wholly between two simulation ticks.
    // Carry its time-weighted share into the next tick, including at 120+ FPS.
    public Vector3 FirstTickInput(Vector3 input, ref Vector3 pending)
    {
        if (Count == 0)
        {
            pending += input * (_duration / Step);
            return Vector3.zero;
        }
        Vector3 first = pending + input * (_first / Step);
        pending = input * Alpha;
        return first;
    }

    public float Fraction(int index)
    {
        return Math.Min(1f, (_first + index * Step) / _duration);
    }
}
