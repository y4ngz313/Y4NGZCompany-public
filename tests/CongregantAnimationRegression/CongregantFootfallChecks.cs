using System;
using System.Collections.Generic;
using Y4NGZCompany.Escalations.Congregation;

// #1336: congregant footsteps step at the clip's own cadence (two per cycle, like vanilla players),
// whatever GaitRate the animator plays at, and a hitch frame never bursts steps to catch up.
internal static class CongregantFootfallChecks
{
    const float Tick = .04f;
    const int SteadyTicks = 250;

    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    // The production sampler: CongregantAI's 0.04 s visual tick advancing one footfall clock from
    // phase 0. A hitch replaces tick `hitchIndex` with one frame of `hitchSeconds`.
    static List<double> Simulate(float walkSeconds, float runBlend, float gait, int ticks,
        int hitchIndex, float hitchSeconds, out float maxSampleAdvance)
    {
        float cycle = CongregantLocomotion.CycleSeconds(walkSeconds, runBlend);
        var footfalls = new List<double>();
        float phase = 0f;
        double time = 0;
        maxSampleAdvance = 0f;
        for (int i = 0; i < ticks; i++)
        {
            float delta = i == hitchIndex ? hitchSeconds : Tick;
            time += delta;
            float before = phase;
            bool footfall = CongregantLocomotion.AdvanceFootfall(ref phase, delta, cycle, gait);
            float advance = phase - before;
            if (advance < 0) advance += 1f;
            maxSampleAdvance = Math.Max(maxSampleAdvance, advance);
            if (footfall) footfalls.Add(time);
        }
        return footfalls;
    }

    static readonly (string Name, float WalkSeconds, float RunBlend, double Expected)[] Clips =
    {
        ("Walk", CongregantLocomotion.WalkClipSeconds, 0f, 1.5),
        ("Run", CongregantLocomotion.WalkClipSeconds, 1f, 2.0 / CongregantLocomotion.RunClipSeconds),
        ("Flee", CongregantLocomotion.FleeClipSeconds, 0f, 2.5),
    };

    static readonly float[] AnimatorGaits = { 1f, 1.41f, 1.53f, 1.83f, 1.99f, 2.35f, 2.56f, 3f };

    static void CheckCadence(string clip, float walkSeconds, float runBlend, float gait, double expected)
    {
        List<double> footfalls = Simulate(walkSeconds, runBlend, gait, SteadyTicks, -1, 0f, out _);
        Require(footfalls.Count >= 2, $"{clip} footfalls at GaitRate {gait} stepped {footfalls.Count} times in 10 s");
        // Rate between the first and last footfall, so the 10 s window's edges do not quantize it.
        double rate = (footfalls.Count - 1) / (footfalls[footfalls.Count - 1] - footfalls[0]);
        Require(Math.Abs(rate - expected) <= .1, $"{clip} footfalls at GaitRate {gait} ran {rate:F2}/s, not {expected:F2}/s");
    }

    static void CheckHitch(string clip, float walkSeconds, float runBlend, float frame)
    {
        const float gait = 3f;
        float cycle = CongregantLocomotion.CycleSeconds(walkSeconds, runBlend);
        // Steady run over the same elapsed time as the hitched one: the hitch never adds steps, and a
        // frame longer than a quarter cycle drops the steps it skipped instead of replaying them.
        int steadyTicks = SteadyTicks - 1 + (int)Math.Round(frame / Tick);
        int steadyCount = Simulate(walkSeconds, runBlend, gait, steadyTicks, -1, 0f, out _).Count;
        bool drops = frame / cycle > .25;
        for (int hitch = 0; hitch <= 60; hitch++)
        {
            List<double> footfalls = Simulate(walkSeconds, runBlend, gait, SteadyTicks, hitch, frame, out float maxAdvance);
            for (int i = 1; i < footfalls.Count; i++)
            {
                double gap = footfalls[i] - footfalls[i - 1];
                Require(gap >= .25 * cycle - 1e-3,
                    $"{clip} with a {frame:F2} s frame at tick {hitch} stepped {gap:F3} s apart, under a quarter cycle");
            }
            Require(drops ? footfalls.Count < steadyCount : footfalls.Count <= steadyCount,
                $"{clip} with a {frame:F2} s frame at tick {hitch} stepped {footfalls.Count} times against the steady {steadyCount}: it caught up");
            Require(maxAdvance < .5f,
                $"{clip} with a {frame:F2} s frame at tick {hitch} advanced {maxAdvance:F3} cycle in one sample, spanning both footfalls");
        }
    }

    internal static void Run()
    {
        foreach (var clip in Clips)
        {
            foreach (float gait in AnimatorGaits)
                CheckCadence(clip.Name, clip.WalkSeconds, clip.RunBlend, gait, clip.Expected);
            // A slowed clip slows its steps with it.
            CheckCadence(clip.Name, clip.WalkSeconds, clip.RunBlend, .65f, clip.Expected * .65);

            CheckHitch(clip.Name, clip.WalkSeconds, clip.RunBlend, .12f);
            CheckHitch(clip.Name, clip.WalkSeconds, clip.RunBlend, 1f);
        }

        Console.WriteLine("CongregantFootfallChecks: footfall cadence and hitch rows passed.");
    }
}
