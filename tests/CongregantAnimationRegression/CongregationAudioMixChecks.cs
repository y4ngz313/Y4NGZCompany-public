using System;
using Y4NGZCompany.Escalations.Congregation;

// #1336: ceremony audio ranges (Lawson's D2) and the chant choir cap. Thresholds are asserted on the
// curve Unity evaluates from the profile's keyframes, not only on the profile's own interpolation.
internal static class CongregationAudioMixChecks
{
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static bool Near(double a, double b, double tolerance) => Math.Abs(a - b) <= tolerance;

    // Unity's AnimationCurve: cubic Hermite per segment on normalized time, clamped outside the keys.
    static double Hermite(CongregationAudioProfile profile, double meters)
    {
        double t = meters / profile.MaxDistance;
        int last = profile.KeyCount - 1;
        if (t <= profile.KeyTime(0))
            return profile.KeyValue(0);
        if (t >= profile.KeyTime(last))
            return profile.KeyValue(last);
        int i = 0;
        while (t > profile.KeyTime(i + 1))
            i++;
        double t0 = profile.KeyTime(i), t1 = profile.KeyTime(i + 1);
        double dt = t1 - t0;
        double s = (t - t0) / dt;
        double s2 = s * s, s3 = s2 * s;
        return (2 * s3 - 3 * s2 + 1) * profile.KeyValue(i)
            + (s3 - 2 * s2 + s) * dt * profile.OutTangent(i)
            + (-2 * s3 + 3 * s2) * profile.KeyValue(i + 1)
            + (s3 - s2) * dt * profile.InTangent(i + 1);
    }

    static void CheckCurve(CongregationAudioProfile profile, string name)
    {
        foreach (float meters in new[] { 0f, 25f, 50f, 80f, 150f, 180f, 250f, 300f, 450f, 500f })
            Require(Near(Hermite(profile, meters), profile.GainAt(meters), 1e-4),
                name + " keyframe curve departs from its linear profile at " + meters + " m");
        for (int i = 0; i < profile.KeyCount - 1; i++)
            foreach (double fraction in new[] { 0.25, 0.5, 0.75 })
            {
                float meters = (float)((profile.KeyTime(i) + fraction * (profile.KeyTime(i + 1) - profile.KeyTime(i))) * profile.MaxDistance);
                Require(Near(Hermite(profile, meters), profile.GainAt(meters), 1e-4),
                    name + " keyframe curve departs from its linear profile at " + meters + " m");
            }
        double previous = Hermite(profile, 0);
        for (int meters = 1; meters <= profile.MaxDistance; meters++)
        {
            double gain = Hermite(profile, meters);
            Require(gain <= previous + 1e-6, name + " gets louder moving away at " + meters + " m");
            previous = gain;
        }
    }

    internal static void Run()
    {
        CongregationAudioProfile horn = CongregationAudioMix.Horn;
        CheckCurve(horn, "Horn");
        Require(horn.Volume == 1f, "Horn volume is not 1");
        Require(horn.MaxDistance >= 450f, "Horn max distance is under 450 m");
        Require(Hermite(horn, 0) == 1, "Horn is not at full gain at 0 m");
        Require(Hermite(horn, 50) >= 0.8, "Horn is under 0.8 at 50 m");
        Require(Hermite(horn, 150) >= 0.5, "Horn is under 0.5 at 150 m");
        Require(Hermite(horn, 300) >= 0.15, "Horn is under 0.15 at 300 m");
        Require(Hermite(horn, 450) >= 0.1, "Horn is inaudible (under 0.1) at 450 m");
        Require(Hermite(horn, 800) >= 0.1, "Horn falls silent beyond its last key (800 m); it must be audible anywhere on the moon");

        CongregationAudioProfile drum = CongregationAudioMix.Drum;
        CheckCurve(drum, "Drum");
        Require(drum.Volume == 1f, "Drum volume is not 1");
        Require(drum.MaxDistance == 250f, "Drum max distance is not 250 m");
        Require(Hermite(drum, 0) == 1, "Drum is not at full gain at 0 m");
        Require(Hermite(drum, 50) >= 0.7, "Drum is under 0.7 at 50 m");
        Require(Hermite(drum, 80) >= 0.5, "Drum is under 0.5 at 80 m");
        Require(Hermite(drum, 180) >= 0.15, "Drum is under 0.15 at 180 m");
        Require(Hermite(drum, 300) == 0, "Drum is still audible at 300 m, beyond its range");
        Require(Hermite(drum, 450) == 0, "Drum is still audible at 450 m, beyond its range");

        CongregationAudioProfile chant = CongregationAudioMix.Chant;
        CheckCurve(chant, "Chant");
        Require(chant.MaxDistance == 100f, "Chant max distance is not 100 m");
        Require(Hermite(chant, 0) == 1, "Chant is not at full gain at 0 m");
        Require(Hermite(chant, 30) >= 0.4, "Chant is under 0.4 at 30 m");
        Require(Hermite(chant, 150) == 0, "Chant is still audible at 150 m, beyond its range");
        for (int singers = 1; singers <= 3; singers++)
            Require(CongregationAudioMix.ChantVolumeFor(singers) >= 0.55f, "Chant volume is under 0.55 with " + singers + " singers");

        // Coherent singers add amplitudes: the summed peak at the curve's maximum stays under full scale.
        // The bound uses the curve's maximum (gain 1), so it also covers a listener 5 m from the ritual
        // with the full 18-singer ring (8 red + 8 black + 3 white, minus the drummer).
        for (int singers = 1; singers <= 32; singers++)
            Require(singers * CongregationAudioMix.ChantVolumeFor(singers) * CongregationAudioMix.TribalLoopPeak <= 1.0,
                "Summed chant of " + singers + " singers at 0 m clips");

        Console.WriteLine("CongregationAudioMixChecks: ceremony audio ranges and chant cap passed.");
    }
}
