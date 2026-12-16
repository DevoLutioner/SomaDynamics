using System;
using System.Collections.Generic;
using ThighPhysicsController;
using UnityEngine;

internal static partial class Program
{
    private static void NativeDisplayCadence()
    {
        int saved = Time.frameCount;
        try
        {
            foreach (float fps in new[] { 24f, 30f, 59f, 59.94f, 60f, 61f, 90f, 120f, 144f, 240f, 0f })
            {
                var target = new DynamicBone_Ver02 { Root = new GameObject("cadence").transform };
                var frame = new NativeMotionFrame();
                var p = new DynamicBone_Ver02.Particle { ParentIndex = 0 };
                var particles = new List<DynamicBone_Ver02.Particle> {
                    new DynamicBone_Ver02.Particle { ParentIndex = -1 }, p };
                const float step = 1f/60f;
                float pending = 0f, prev = 0f, peakError = 0f;
                int solved = 0;
                for (int i = 0; i < 1200; ++i)
                {
                    float dt = fps > 0 ? 1f/fps : i%2 == 0 ? 0.008f : 0.024f;
                    ++Time.frameCount;
                    frame.Begin(target, dt, pending, Vector3.zero);
                    pending += dt;
                    while (pending >= step)
                    {
                        pending -= step;
                        p.Position = new Vector3(++solved * 0.001f, 0f, 0f);
                        frame.Capture(particles);
                    }
                    Vector3 raw = p.Position;
                    frame.Present(particles, pending / step);
                    float x = p.Position.x;
                    frame.RestoreSimulation();
                    Assert((raw - p.Position).sqrMagnitude == 0f, "pose leaked after catch-up");
                    if (i > 20)
                        peakError = Math.Max(peakError, Math.Abs((x - prev) / (0.001f * dt / step) - 1f));
                    prev = x;
                }
                Assert(peakError < 0.002f, "native speed error " + peakError + " at " + fps);
            }
        }
        finally { Time.frameCount = saved; }
    }

    private static void NativePoseDisplay()
    {
        int saved = Time.frameCount;
        try
        {
            var target = new DynamicBone_Ver02 { Root = new GameObject("native body").transform };
            var root = new DynamicBone_Ver02.Particle { ParentIndex = -1 };
            var tip = new DynamicBone_Ver02.Particle { ParentIndex = 0, PrevPosition = Vector3.one };
            var particles = new List<DynamicBone_Ver02.Particle> { root, tip };
            var m = new NativeMotionFrame();
            var profile = NativeBodyParams.CreateDefault(FleshPartId.Breast);
            void Frame(float x, float pending, float expected)
            {
                ++Time.frameCount;
                profile.MotionResponse = 0.84f;
                m.BindProfile(profile);
                m.Begin(target, 1f / 120f, pending, target.Root.position);
                tip.Position = new Vector3(x, 0, 0);
                if (pending > 0f) m.Capture(particles);
                m.Present(particles, pending == 0f ? 0.5f : 0f);
                Assert(Math.Abs(tip.Position.x - expected) < 1e-6f, "visible pose " + tip.Position.x);
                m.RestoreSimulation();
                Assert(Math.Abs(tip.Position.x - x) < 1e-6f && (tip.PrevPosition - Vector3.one).sqrMagnitude < 1e-9f,
                    "display wrote back into the simulation");
            }
            // At 120 Hz a skipped native tick must carry both samples, even if
            // a different plugin has disabled DynamicBone's skip routine.
            foreach (float drive in new[] { 0f, 1f, 1.5f })
            {
                var partial = new NativeMotionFrame { MotionDrive = drive };
                root.Position = target.Root.position = Vector3.zero;
                tip.Inert = 0.4f;
                tip.Position = Vector3.zero;
                tip.PrevPosition = Vector3.one;
                partial.Begin(target, 1f/120f, 1f/120f, Vector3.zero);
                ++Time.frameCount;
                var move = new Vector3(0.012f, 0, 0);
                target.Root.position = move;
                partial.Begin(target, 1f/120f, 0f, Vector3.zero);
                Assert(partial.CarryBetweenTicks(particles, move, move), "skip not owned");
                Assert((root.Position - move).sqrMagnitude < 1e-12f &&
                    Math.Abs(tip.Position.x - move.x * (1f - 0.6f * drive)) < 1e-6f &&
                    (tip.PrevPosition - tip.Position - Vector3.one).sqrMagnitude < 1e-12f,
                    "partial tick lost translation or changed velocity");
                ++Time.frameCount;
                partial.Begin(target, 1f/120f, 1f/120f, move);
                Assert(!partial.CarryBetweenTicks(particles, move, move), "full step took a second carry");
            }
            root.Position = target.Root.position = Vector3.zero;
            tip.PrevPosition = Vector3.one;
            Frame(0f, 0f, 0f);
            Frame(0.01f, 1f/120f, 0.01f);
            Frame(0.015f, 0f, 0.01f);
            Frame(0.03f, 1f/120f, 0.01f);
            Frame(0.035f, 0f, 0.0125f);
            profile = profile.Clone();
            Frame(-0.025f, 1f/120f, -0.025f);
            Frame(-0.02f, 0f, -0.02f);
            Time.frameCount += 5;
            Frame(-0.01f, 1f/120f, -0.01f);
            Frame(-0.03f, 1f/120f, -0.03f);
            m.ClearPose();
            Frame(0.05f, 1f/120f, 0.05f);
            target.Root.position = new Vector3(2, 0, 0);
            ++Time.frameCount;
            m.Begin(target, 1f/120f, 0f, Vector3.zero);
            tip.Position = target.Root.position;
            m.Present(particles, 0.5f);
            Assert(tip.Position.x == 2f, "teleport interpolated across old pose");
            m.RestoreSimulation();
        }
        finally { Time.frameCount = saved; }
    }
}
