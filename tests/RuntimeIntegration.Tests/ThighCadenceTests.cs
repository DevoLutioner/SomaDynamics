using System;
using ThighPhysicsController;
using UnityEngine;

internal static partial class Program
{
    private static ThighFleshJiggle MediumThigh(int rate, out Transform upper)
    {
        var root = new GameObject("thigh cadence");
        upper = Thigh(root.transform, "L");
        var control = root.AddComponent<ChaControl>();
        var component = root.AddComponent<ThighFleshJiggle>();
        var p = FleshTuning.CreateFeelPreset(FleshPartId.Thigh, FleshFeelPreset.Natural);
        p.GamePhysics = true;
        component.Initialize(control, p, FleshPartId.Thigh);
        Time.deltaTime = 1f / rate;
        Tick(component, 2 * rate);
        return component;
    }

    private static void HeldThighCadence()
    {
        float saved = Time.deltaTime;
        try
        {
            double reference = 0;
            foreach (int rate in new[] { 30, 60, 120 })
            {
                var jiggle = MediumThigh(rate, out var upper);
                double energy = 0;
                float previous = 0f, velocity = 0f, change = 0f;
                for (int i = 1; i <= rate * 3; ++i)
                {
                    // Intentionally hold each source position for 1, 2 or 4 render frames.
                    int sourceFrame = i * 30 / rate;
                    float x = 0.043f * (float)Math.Sin(7.0 * sourceFrame / 30.0);
                    upper.parent.localPosition = new Vector3(x, 0, 0);
                    Tick(jiggle, 1);
                    float offset = upper.localPosition.x;
                    float step = offset - previous;
                    if (i > rate)
                    {
                        energy += offset * offset;
                        change = Math.Max(change, Math.Abs(step - velocity));
                    }
                    previous = offset;
                    velocity = step;
                }
                double rms = Math.Sqrt(energy / (2 * rate));
                if (rate == 30) reference = rms;
                Assert(rms > 0.005 && rms < 0.010 && Math.Abs(rms / reference - 1) < 0.08,
                    "held animation changed amplitude at " + rate + " FPS: " + rms);
                Assert(change < 0.001, "alternating drive at " + rate + " FPS: " + change);
            }
        }
        finally { Time.deltaTime = saved; }
    }

    private static void ThighPartialStep()
    {
        float saved = Time.deltaTime;
        try
        {
            var jiggle = MediumThigh(120, out var upper);
            Vector3 start = upper.parent.localPosition;
            Vector3 moved = start + new Vector3(0.01f, 0, 0);
            upper.parent.localPosition = moved;
            Tick(jiggle, 1);
            upper.parent.localPosition = start;
            Tick(jiggle, 5);
            Assert(Math.Abs(upper.localPosition.x) < 0.00001f, "sub-tick pose spike injected an impulse");
            upper.parent.localPosition = moved;
            Tick(jiggle, 5);
            Assert(upper.localPosition.x < -0.001f, "sustained movement lost at a tick boundary");
        }
        finally { Time.deltaTime = saved; }
    }

    private static void MediumThighReturn()
    {
        float saved = Time.deltaTime;
        try
        {
            const int rate = 120;
            var jiggle = MediumThigh(rate, out var upper);
            float rest = upper.localPosition.y;
            Assert(Math.Abs(rest + 0.105175f) < 0.00002f, "medium rest gravity changed");
            for (int i = 1; i <= rate / 2; ++i)
            {
                float t = i / (float)rate;
                upper.parent.localPosition = new Vector3(0.24f * t * t, 0, 0);
                Tick(jiggle, 1);
            }
            int high = 0, low = 0;
            float peak = 0, reverse = 0, jump = 0, previous = upper.localPosition.x;
            for (int i = 1; i <= rate; ++i)
            {
                Tick(jiggle, 1);
                float x = upper.localPosition.x;
                if (x > peak) { peak = x; high = i; }
                if (x < reverse) { reverse = x; low = i; }
                jump = Math.Max(jump, Math.Abs(x - previous));
                previous = x;
            }
            Assert(peak > 0.013f && reverse < -0.003f && jump < 0.005f,
                "natural stop lost motion or snapped: " + peak + "/" + reverse + "/" + jump);
            Assert(high >= 9 && high <= 14, "unexpected stop-to-peak latency: " + high);
            Assert(low - high >= 14 && low - high <= 21 && Math.Abs(previous) < 0.0001f &&
                Math.Abs(upper.localPosition.y - rest) < 0.00001f, "stop timing or rest position changed");
        }
        finally { Time.deltaTime = saved; }
    }

    private static void ThighContinuity()
    {
        var p = new ChainParticle {
            ThighHistory = new Vector3(-0.06f, 0, 0),
            PreviousOutput = new Vector3(0.006f, 0, 0),
            Output = new Vector3(0.05f, 0, 0)
        };
        Vector3 Read(float t) => FleshChainSolver.InterpolateThigh(p, t, Quaternion.identity, Vector3.one, 0.02f);
        const float h = 0.001f;
        Vector3 left = Read(1f), before = (left - Read(1f - h)) / h;
        p.ThighHistory = p.PreviousOutput;
        p.PreviousOutput = p.Output;
        p.Output = new Vector3(-0.04f, 0, 0);
        Vector3 right = Read(0f), after = (Read(h) - right) / h;
        Assert((left - right).magnitude < 1e-6f && (before - after).magnitude < 0.0001f,
            "velocity break at the fixed clock boundary");
        for (int i = 0; i <= 16; ++i)
            Assert(Read(i / 16f).magnitude <= 0.020001f, "render interpolation exceeded travel");
    }
}
