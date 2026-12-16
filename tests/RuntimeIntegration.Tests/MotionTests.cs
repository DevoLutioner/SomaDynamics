using System;
using ThighPhysicsController;
using UnityEngine;

internal static partial class Program
{
    private static void RegisterMotionTests()
    {
        Run("native catch-up preserves particle history in world space", NativeHistory);
        Run("pause, hitch and teleport clear stale motion", TimeDiscontinuities);
        Run("native MMD response scales motion at unchanged damping", NativeDanceResponse);
        Run("native display stays continuous across 60 Hz and catch-up steps", NativeDisplayCadence);
        Run("smooth native display preserves physics and resets on pose changes", NativePoseDisplay);
        Run("thigh moves through rest after a dance stop", ThighStopRebound);
        Run("medium thigh follows held animation at 30, 60, and 120 Hz", HeldThighCadence);
        Run("thigh rejects a single-frame glitch but follows a sustained move", ThighPartialStep);
        Run("medium thigh decelerates after a stop and preserves gravity", MediumThighReturn);
        Run("thigh interpolation preserves velocity across clipped ticks", ThighContinuity);
        Run("landing impulse survives a partial simulation tick", SubframeLanding);
        Run("MMD belly response preserves accents across the high range", BellyDanceResponse);
        Run("belly motion remains visible across all dance levels", BellyPresetMotion);
        Run("belly static gravity and maximum travel", BellyRestAndTravel);
        foreach (FleshPartId part in new[] { FleshPartId.Thigh, FleshPartId.Arm, FleshPartId.Belly })
        foreach (bool chain in new[] { false, true })
        {
            string name = part + (chain ? " Chain" : " Spring");
            Run(name + " motion across render rates", () => CheckRenderRates(part, chain));
            Run(name + " response to panel values", () => CheckPanelValues(part, chain));
            Run(name + " rotating joint across render rates", () => CheckAngularRates(part, chain));
        }
    }

    private static void NativeHistory()
    {
        var target = new DynamicBone_Ver02 { Root = new GameObject("root").transform };
        var frame = new NativeMotionFrame();
        Vector3 start = new Vector3(1f, 2f, 3f);
        target.Root.position = start;
        frame.Begin(target, 1f / 60f, 0f, start);
        target.Root.position += new Vector3(0.03f, 0f, 0f);
        target.Root.rotation = Quaternion.AngleAxis(15f, new Vector3(0f, 1f, 0f));
        // The game's float subtraction carries the previous frame's fraction.
        frame.Begin(target, 1f / 20f, 0.001f, start);
        Assert(frame.Remaining == 3, "native tick count differs from game");
        var p = new DynamicBone_Ver02.Particle { Position = start + Vector3.one, PrevPosition = start };
        var particles = new System.Collections.Generic.List<DynamicBone_Ver02.Particle> { p };
        Vector3 move = Vector3.zero;
        while (frame.Remaining > 0)
        {
            frame.Step(particles, ref move);
            Assert(move.magnitude > 0f && move.magnitude < 0.03f, "movement concentrated in a single native tick");
        }
        Assert((p.Position - start - Vector3.one).magnitude < 0.00001f &&
            (p.PrevPosition - start).magnitude < 0.00001f, "substep basis leaked into final world pose");
        frame.Begin(target, 0.5f, 0f, target.Root.position);
        Assert(frame.Remaining == 0, "a stall replayed native motion");
    }

    private static void NativeDanceResponse()
    {
        foreach (int rate in new[] { 20, 60, 120 })
        foreach (float response in new[] { 0f, 0.5f, 1f, 1.5f, 2f })
        {
            var root = new GameObject("dance root").transform;
            var target = new DynamicBone_Ver02 { Root = root };
            var frame = new NativeMotionFrame { MotionDrive = NativeBodyTuning.MotionDrive(response) };
            frame.Begin(target, 1f / rate, 0f, Vector3.zero);
            var p = new DynamicBone_Ver02.Particle { ParentIndex = 0, Inert = 0.5f };
            var particles = new System.Collections.Generic.List<DynamicBone_Ver02.Particle> { p };
            root.position = new Vector3(0.015f, 0f, 0f);
            frame.Begin(target, 1f / rate, 0f, Vector3.zero);
            int steps = Math.Max(1, frame.Remaining);
            for (int i = 0; i < steps; i++)
            {
                Vector3 move = root.position;
                if (frame.Remaining > 0) frame.Step(particles, ref move);
                // Both the native integrator and its skipped-frame path carry Inert.
                p.Position += move * p.Inert;
                p.PrevPosition += move * p.Inert;
            }
            float lag = root.position.x - p.Position.x;
            Assert(Math.Abs(lag - 0.0075f * frame.MotionDrive) < 1e-5, "native motion gain " + response + " at " + rate);
        }
    }

    private static void BellyDanceResponse()
    {
        foreach (bool chain in new[] { false, true })
        {
            double previous = 0;
            foreach (float response in new[] { 0.5f, 1f, 1.5f, 2f })
            {
                double current = MeasureMotion(FleshPartId.Belly, chain, 60, distance: 0.025f,
                    configure: p => { FleshTuning.SetSoftness(p, FleshPartId.Belly, 1.25f); FleshTuning.SetMotionTarget(p, response); });
                Assert(current > previous * 1.03, "enhanced belly response flattened or reversed at " + response);
                previous = current;
            }
        }
    }

    private static void BellyPresetMotion()
    {
        // Each floor is at least 40% above the measured 2.0.1 preset on this trajectory.
        double[,] minimum = { { 0.0033, 0.0067, 0.0113 }, { 0.00155, 0.0049, 0.0103 } };
        foreach (bool chain in new[] { false, true })
        {
            foreach (FleshFeelPreset preset in Enum.GetValues(typeof(FleshFeelPreset)))
            {
                double rms = MeasureMotion(FleshPartId.Belly, chain, 60, distance: 0.022f,
                    configure: p => FleshTuning.ApplyFeelPreset(p, FleshPartId.Belly, preset));
                Console.WriteLine("  belly {0} {1} RMS {2:G5}", chain ? "Chain" : "Spring", preset, rms);
                Assert(rms >= minimum[chain ? 1 : 0, (int)preset], "missing abdominal dance amplitude at " + preset);
            }
            double tight = MeasureMotion(FleshPartId.Belly, chain, 60, 2f, distance: 0.022f,
                configure: p => { FleshTuning.SetSoftness(p, FleshPartId.Belly, 0f); FleshTuning.SetMotionTarget(p, 2f); });
            Console.WriteLine("  belly {0} tight 2/0/2 RMS {1:G5}", chain ? "Chain" : "Spring", tight);
            Assert(tight >= (chain ? 0.00115 : 0.0047), "tight abdominal motion disappears at maximum response");
        }
    }

    private static void BellyRestAndTravel()
    {
        // Static Y offsets measured with the shipped 2.0.1 solver on this same rig.
        float[,] referenceSag = { { -0.0108293f, -0.0390160f }, { -0.0108746f, -0.0407812f } };
        float saved = Time.deltaTime;
        try
        {
            foreach (bool chain in new[] { false, true })
            foreach (float response in new[] { 0f, 2f })
            {
                var rig = new GameObject("abdominal limits");
                Transform anchor = Bone(rig.transform, "cf_j_spine03", Vector3.zero);
                Vector3 rest = new Vector3(0f, -0.06f, 0f);
                Transform bone = Bone(anchor, "cf_s_waist01", rest);
                var p = ThighParams.CreatePartDefaults(FleshPartId.Belly);
                p.GamePhysics = chain;
                FleshTuning.ApplyLevelTargets(p, FleshPartId.Belly, 2f, 2f, response);
                p.Gravity = p.Chain.Gravity = FleshParameterRanges.GravityMax;
                p.Bones.Thigh01.Amp = p.ChainBones.Thigh01.Amp = FleshParameterRanges.BoneAmplitudeMax;
                var component = rig.AddComponent<ThighFleshJiggle>();
                component.Initialize(rig.AddComponent<ChaControl>(), p, FleshPartId.Belly);
                Time.deltaTime = 1f / 60f;
                Tick(component, 120);
                Vector3 stationary = bone.localPosition - rest;
                float expectedY = referenceSag[chain ? 1 : 0, response == 0f ? 0 : 1];
                Assert(Math.Abs(stationary.y - expectedY) < 1e-6f, "static belly sag changed");
                float peak = 0f;
                for (int i = 0; i < 180; i++)
                {
                    anchor.localPosition = new Vector3(0.08f * (float)Math.Sin(i * 0.18f), 0f, 0f);
                    Tick(component, 1);
                    Vector3 offset = bone.localPosition - rest;
                    Assert(offset.magnitude <= FleshSolverMath.BellyTotalOffsetLimit + 1e-5f, "maximum belly travel escaped its limit");
                    peak = Math.Max(peak, (offset - stationary).magnitude);
                }
                Assert(response == 0f ? peak < 1e-5f : peak > 0.005f, "belly response at maximum gravity " + response);
                // Maximum softness has a deliberately slow return even in 2.0.1.
                Tick(component, 1200);
                Assert((bone.localPosition - rest - stationary).magnitude < 1e-5f, "belly did not settle to its static gravity offset");
            }
        }
        finally { Time.deltaTime = saved; }
    }

    private static void TimeDiscontinuities()
    {
        float saved = Time.deltaTime;
        try
        {
            foreach (bool chain in new[] { false, true })
            {
                var root = new GameObject("time change");
                var first = Thigh(root.transform, "L");
                var component = CreatePart(root.AddComponent<ChaControl>(), chain);
                Transform distal = first.GetChild(0);
                Vector3 rest = distal.localPosition;
                Time.deltaTime = 1f / 15f;
                for (int i = 0; i < 12; i++)
                {
                    // Every interval exceeds the old distance-only cut threshold.
                    // Vary speed smoothly so a physical acceleration response is observable.
                    first.parent.localPosition += new Vector3(0.16f + 0.018f * (float)Math.Sin(i * 0.6), 0f, 0f);
                    Tick(component, 1);
                }
                Assert(Math.Abs(distal.localPosition.x - rest.x) > 1e-5,
                    "continuous fast motion treated every low FPS frame as a teleport");
                Vector3 beforePause = distal.localPosition;
                Time.deltaTime = 0f;
                Tick(component, 3);
                Assert((distal.localPosition - beforePause).sqrMagnitude < 1e-12f, "pause advanced the solver");
                Time.deltaTime = 0.5f;
                first.parent.localPosition += new Vector3(4f, 0f, 0f);
                Tick(component, 1);
                Assert((distal.localPosition - rest).magnitude < 1e-5, "hitch baked the old displacement");
                Time.deltaTime = 1f / 60f;
                Tick(component, 3);
                Assert(Math.Abs(distal.localPosition.x - rest.x) < 1e-5, "resume replayed the teleport");
            }
        }
        finally { Time.deltaTime = saved; }
    }

    private static void SubframeLanding()
    {
        double remainder = 0;
        Vector3 pending = Vector3.zero;
        float half = 1f / 120f;
        var hit = new FleshSimulationFrame(half, ref remainder);
        Assert(hit.Count == 0 && hit.FirstTickInput(Vector3.one * 2f, ref pending).sqrMagnitude == 0f,
            "partial tick advanced early");
        var still = new FleshSimulationFrame(half, ref remainder);
        Assert(still.Count == 1 && (still.FirstTickInput(Vector3.zero, ref pending) - Vector3.one).sqrMagnitude < 1e-8f,
            "landing disappeared between two render frames");
    }

    private static void ThighStopRebound()
    {
        float saved = Time.deltaTime;
        try
        {
            foreach (int rate in new[] { 20, 60, 120 })
            foreach (bool chain in new[] { false, true })
            {
                var root = new GameObject("dance landing");
                Transform upper = Thigh(root.transform, "L");
                var control = root.AddComponent<ChaControl>();
                var component = root.AddComponent<ThighFleshJiggle>();
                var p = FleshTuning.CreateFeelPreset(FleshPartId.Thigh, FleshFeelPreset.Dance);
                p.GamePhysics = chain;
                component.Initialize(control, p, FleshPartId.Thigh);
                Time.deltaTime = 1f / rate;
                Tick(component, rate / 2);
                float rest = upper.localPosition.x;
                for (int i = 1; i <= rate / 2; i++)
                {
                    float t = i / (float)rate;
                    upper.parent.localPosition = new Vector3(0.24f * t * t, 0f, 0f);
                    Tick(component, 1);
                }
                float positive = 0f, negative = 0f, tail = 0f;
                for (int i = 1; i <= rate * 2; i++)
                {
                    Tick(component, 1);
                    float x = upper.localPosition.x - rest;
                    if (i < rate * 0.65f)
                    {
                        positive = Math.Max(positive, x);
                        negative = Math.Min(negative, x);
                    }
                    if (i > rate) tail = Math.Max(tail, Math.Abs(x));
                }
                Assert(positive > 0.001f && negative < -0.00015f &&
                    tail < positive * 0.07f, "thigh stop at " + rate + " FPS (chain=" + chain +
                    "): peaks " + positive + ", " + negative + ", tail " + tail);
            }
        }
        finally { Time.deltaTime = saved; }
    }

    private static void CheckRenderRates(FleshPartId part, bool chain)
    {
        double reference = MeasureMotion(part, chain, 60);
        Assert(reference > 1e-8, "animated rig produced no measurable motion");
        bool passed = true;
        foreach (int rate in new[] { 10, 15, 20, 24, 30, 45, 120, 0 })
        {
            double ratio = MeasureMotion(part, chain, rate) / reference;
            Console.WriteLine("  {0} {1} {2}: RMS/60 = {3:F3}", part, chain ? "Chain" : "Spring",
                rate == 0 ? "variable" : rate.ToString(), ratio);
            passed &= ratio >= 0.85 && ratio <= 1.15;
        }
        Assert(passed, "same motion differs by more than 15% from 60 FPS");
    }

    private static void CheckAngularRates(FleshPartId part, bool chain)
    {
        double reference = MeasureMotion(part, chain, 60, rotate: true);
        Assert(reference > 1e-8, "rotation produced no measurable displacement");
        foreach (int rate in new[] { 15, 24, 120, 0 })
        {
            double ratio = MeasureMotion(part, chain, rate, rotate: true) / reference;
            Assert(Math.Abs(ratio - 1) <= 0.15, "angular motion ratio " + ratio + " at " + rate + " FPS");
        }
    }

    private static void CheckPanelValues(FleshPartId part, bool chain)
    {
        double low = MeasureMotion(part, chain, 60, 0.5f);
        double high = MeasureMotion(part, chain, 60, 1f);
        double zero = MeasureMotion(part, chain, 60, 0f);
        Console.WriteLine("  strength 0/0.5/1 RMS = {0:G4}/{1:G4}/{2:G4}", zero, low, high);
        Assert(zero < 1e-8 && low > 1e-8 && high > 1.5 * low, "strength does not scale visible motion");
        double noDrive = MeasureMotion(part, chain, 60, configure: p => FleshTuning.SetMotionTarget(p, 0f));
        Assert(noDrive < 1e-8, "zero motion response still injects horizontal motion");
        double normal = MeasureMotion(part, chain, 60, distance: 0.001f,
            configure: p => FleshTuning.SetMotionTarget(p, 1f));
        double enhanced = MeasureMotion(part, chain, 60, distance: 0.001f,
            configure: p => FleshTuning.SetMotionTarget(p, 2f));
        Assert(enhanced > normal * 1.1, "enhanced input is indistinguishable in unsaturated motion");
        double axisOff = MeasureMotion(part, chain, 60, configure: p =>
        {
            for (int i = 0; i < 4; i++) (chain ? p.ChainBones : p.Bones).Get(i).AxisX = 0f;
        });
        Assert(axisOff < 1e-8, "zero X mask still writes horizontal displacement");
        if (chain)
        {
            double noInertia = MeasureMotion(part, true, 60, configure: p => p.Chain.Inert = 0f);
            Assert(noInertia < 1e-8, "chain inertia did not reach the solver");
            double one = MeasureMotion(part, true, 60, configure: p => p.Chain.JitterFreq = 1f);
            double three = MeasureMotion(part, true, 60, configure: p => p.Chain.JitterFreq = 3f);
            Assert(three < one * 0.95, "enhanced chain return speed has no effect");
        }
        else
        {
            double loose = MeasureMotion(part, false, 60, distance: 0.001f, configure: p => p.Thigh00.Stiffness = 0f);
            double tight = MeasureMotion(part, false, 60, distance: 0.001f, configure: p => p.Thigh00.Stiffness = 1f);
            Assert(tight < 0.9 * loose, "spring stiffness only changed the safety limit");
        }
    }

    // Animate the same parent trajectory in seconds. Measure the written local
    // X offsets after warm-up, time-weighted so long frames count proportionally.
    private static double MeasureMotion(FleshPartId part, bool chain, int rate, float strength = 0.8f,
        bool rotate = false, float distance = 0.015f, Action<ThighParams> configure = null)
    {
        GameObject root = new GameObject("animated character");
        ChaControl control = root.AddComponent<ChaControl>();
        FleshChainDef def = FleshPartDef.Get(part).Chains[0];
        Transform anchor = Bone(root.transform, def.AnchorTemplate.Replace("{side}", "L"), Vector3.zero);
        Transform[] bones = new Transform[def.BoneNameTemplates.Length];
        for (int i = 0; i < bones.Length; i++)
            bones[i] = Bone(anchor, def.BoneNameTemplates[i].Replace("{side}", "L"), new Vector3(0f, -0.06f * (i + 1), 0f));
        ThighParams p = ThighParams.CreatePartDefaults(part);
        p.Enabled = true;
        p.GamePhysics = chain;
        FleshTuning.SetStrength(p, strength);
        if (configure != null) configure(p);
        ThighFleshJiggle component = root.AddComponent<ThighFleshJiggle>();
        component.Initialize(control, p, part);
        Action update = (Action)LateUpdate.CreateDelegate(typeof(Action), component);
        double sum = 0, duration = 0, elapsed = 0;
        float previousDt = Time.deltaTime;
        try
        {
            for (int frame = 0; elapsed < 6 - 1e-7; frame++)
            {
                double dt = rate == 0 ? (frame % 2 == 0 ? 1d / 20 : 1d / 60) : 1d / rate;
                elapsed += dt;
                Time.deltaTime = (float)dt;
                Time.frameCount++;
                Time.realtimeSinceStartup += Time.deltaTime;
                float phase = (float)Math.Sin(2 * Math.PI * elapsed);
                if (rotate) anchor.localRotation = Quaternion.AngleAxis(10f * phase, new Vector3(0f, 0f, 1f));
                else anchor.localPosition = new Vector3(phase * distance, 0f, 0f);
                update();
                if (elapsed <= 2 + 1e-7) continue;
                foreach (Transform bone in bones) sum += bone.localPosition.x * bone.localPosition.x * dt;
                duration += dt;
            }
            return Math.Sqrt(sum / duration);
        }
        finally { Time.deltaTime = previousDt; }
    }
}
