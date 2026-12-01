using System;
using System.Collections.Generic;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

// The light's flutter (HudFlickerModel), on the pure type: a flutter never periodic, 10 to 20 s apart on average, one present
// surface at a time at the approved depth and length, nothing at light 0, the deeper of a hit, a burst of insanity and a
// flutter winning, the driver's clear on death and a hidden HUD. Every row steps by hand. Every message starts with its row id.
internal static class HudFlutterRows
{
    private const int Count = HudFlickerModel.SurfaceCount;
    private const int All = ((1 << Count) - 1) & ~1; // every surface but None
    private const float Frame = 1f / 144f;
    private const float Light = 1f;

    // One flutter seen from outside: when it began, how long it lasted (to the first step that showed it gone), the surface
    // and the depth it took it down by.
    private sealed class Flutter
    {
        internal float Start;
        internal float Length;
        internal float Depth;
        internal int Surface;
    }

    private sealed class Trace
    {
        internal readonly List<Flutter> Flutters = new List<Flutter>();
        internal int ChangedFrames;
        internal int SeveralAtOnce; // steps that showed more than one surface down
        internal int Frames;

        internal List<float> Intervals()
        {
            var intervals = new List<float>();
            for (int i = 1; i < Flutters.Count; i++)
                intervals.Add(Flutters[i].Start - Flutters[i - 1].Start);
            return intervals;
        }
    }

    internal static void Run(Action<bool, string> check)
    {
        NeverPeriodic(check);
        TenToTwentySeconds(check);
        OnePresentSurfaceAtTheApprovedDepth(check);
        NothingWithoutASurface(check);
        OnlyOnSurfacesThatShow(check);
        NothingAtLightZero(check);
        DeepestDipWins(check);
        SameSeedSameOutput(check);
        DriverClearsOnDeathAndHidden(check);
    }

    // Steps the model from 0 to seconds and lists its flutters; hit is a display brightness (1 for none).
    private static Trace Simulate(HudFlickerModel model, float seconds, float light, int present, float insanity = 0f, float hit = 1f, float start = 0f, Func<float, int> showing = null)
    {
        var trace = new Trace();
        Flutter open = null;
        int steps = (int)((seconds - start) / Frame);
        for (int i = 0; i < steps; i++)
        {
            float now = start + i * Frame;
            model.Step(now, insanity, light, hit, showing != null ? showing(now) : present);
            trace.Frames++;
            if (model.Changed == 0)
                continue;

            trace.ChangedFrames++;
            int down = 0;
            int surface = 0;
            float depth = 0f;
            for (int s = 1; s < Count; s++)
            {
                float m = model.Multiplier((HudFlickerSurface)s);
                if (m < 1f)
                {
                    down++;
                    surface = s;
                    depth = Math.Max(depth, 1f - m);
                }
            }

            if (down > 1)
                trace.SeveralAtOnce++;
            if (down == 0 && open != null)
            {
                open.Length = now - open.Start;
                open = null;
            }
            else if (down == 1 && open == null)
            {
                open = new Flutter { Start = now, Surface = surface, Depth = depth };
                trace.Flutters.Add(open);
            }
        }

        return trace;
    }

    private static float Mean(List<float> values)
    {
        double sum = 0;
        foreach (float value in values)
            sum += value;
        return values.Count == 0 ? 0f : (float)(sum / values.Count);
    }

    private static float Min(List<float> values)
    {
        float min = float.MaxValue;
        foreach (float value in values)
            min = Math.Min(min, value);
        return min;
    }

    private static float Max(List<float> values)
    {
        float max = float.MinValue;
        foreach (float value in values)
            max = Math.Max(max, value);
        return max;
    }

    private static bool Near(float actual, float expected, float tolerance = 1e-5f) => Math.Abs(actual - expected) < tolerance;

    private static float FlutterDepth(float light) => 1f - VisorHudLightPlan.SurfaceAlpha(1f - HudFlickerModel.FlutterDim * light, light);

    // FLK-R5-FLUTTER-APERIODIC: over 120 s no two consecutive intervals are equal within a frame and they spread over a second.
    private static void NeverPeriodic(Action<bool, string> check)
    {
        foreach (uint seed in new[] { 1u, 2u, 3u, 4u, 5u })
        {
            Trace trace = Simulate(new HudFlickerModel(seed), 120f, Light, All);
            List<float> intervals = trace.Intervals();
            bool unequal = true;
            for (int i = 1; i < intervals.Count; i++)
                unequal &= Math.Abs(intervals[i] - intervals[i - 1]) > Frame;
            float spread = intervals.Count > 0 ? Max(intervals) - Min(intervals) : 0f;
            Console.WriteLine($"FLK-R5-FLUTTER-APERIODIC: seed {seed}: {intervals.Count} intervals over 120 s, min {Min(intervals):F2} s, max {Max(intervals):F2} s, spread {spread:F2} s.");
            check(intervals.Count >= 4 && unequal && spread > 1f,
                $"FLK-R5-FLUTTER-APERIODIC: seed {seed}, the {intervals.Count} start-to-start intervals over 120 s at 144 fps are never equal to their neighbour within a frame and spread {spread:F2} s (above 1).");
        }
    }

    // FLK-R5-FLUTTER-MEAN: about one flutter every 10 to 20 s across the HUD, each interval inside that range.
    private static void TenToTwentySeconds(Action<bool, string> check)
    {
        var everyInterval = new List<float>();
        foreach (uint seed in new[] { 1u, 2u, 3u, 4u, 5u, 6u })
        {
            Trace trace = Simulate(new HudFlickerModel(seed), 3600f, Light, All);
            List<float> intervals = trace.Intervals();
            float mean = Mean(intervals);
            everyInterval.AddRange(intervals);
            Console.WriteLine($"FLK-R5-FLUTTER-MEAN: seed {seed}: {trace.Flutters.Count} flutters over 3600 s, mean interval {mean:F2} s.");
            check(intervals.Count > 150 && mean > HudFlickerModel.FlutterGapMin && mean < HudFlickerModel.FlutterGapMax
                    && Min(intervals) >= HudFlickerModel.FlutterGapMin - 1e-3f && Max(intervals) <= HudFlickerModel.FlutterGapMax + Frame + 1e-3f,
                $"FLK-R5-FLUTTER-MEAN: seed {seed}, over 3600 s there are {trace.Flutters.Count} flutters, mean interval {mean:F2} s inside 10 to 20, every interval from {Min(intervals):F2} to {Max(intervals):F2} s.");
        }

        Console.WriteLine($"FLK-R5-FLUTTER-MEAN: overall over 6 seeds: {everyInterval.Count} intervals, mean {Mean(everyInterval):F2} s, min {Min(everyInterval):F2} s, max {Max(everyInterval):F2} s.");
    }

    // FLK-R5-FLUTTER-DIP: each flutter dips exactly one present surface by the approved depth for 30 to 70 ms; never an absent one.
    private static void OnePresentSurfaceAtTheApprovedDepth(Action<bool, string> check)
    {
        foreach (float light in new[] { 0.5f, 1f, 2f })
        {
            float expected = FlutterDepth(light);
            var seen = new HashSet<int>();
            bool depths = true;
            bool lengths = true;
            float shortest = float.MaxValue;
            float longest = 0f;
            int flutters = 0;
            int several = 0;
            foreach (uint seed in new[] { 1u, 2u, 3u })
            {
                Trace trace = Simulate(new HudFlickerModel(seed), 3600f, light, All);
                several += trace.SeveralAtOnce;
                foreach (Flutter flutter in trace.Flutters)
                {
                    flutters++;
                    seen.Add(flutter.Surface);
                    depths &= Near(flutter.Depth, expected);
                    lengths &= flutter.Length >= HudFlickerModel.FlutterMinSeconds - 1e-4f && flutter.Length <= HudFlickerModel.FlutterMaxSeconds + Frame + 1e-4f;
                    shortest = Math.Min(shortest, flutter.Length);
                    longest = Math.Max(longest, flutter.Length);
                }
            }

            Console.WriteLine($"FLK-R5-FLUTTER-DIP: light {light}: alpha dip {expected:F4}, display dip {HudFlickerModel.FlutterDim * light:F3} (brightness {1f - HudFlickerModel.FlutterDim * light:F2}), length {shortest * 1000:F0} to {longest * 1000:F0} ms over {flutters} flutters.");

            check(flutters > 400 && depths && lengths && several == 0 && seen.Count == Count - 1,
                $"FLK-R5-FLUTTER-DIP: at light {light}, {flutters} flutters over 3 seeds and 3600 s each dip exactly one surface (all {seen.Count} present surfaces were drawn, {several} steps showed two) by 1 - SurfaceAlpha(1 - 0.2 x light, light) = {expected:F4} for {shortest * 1000:F0} to {longest * 1000:F0} ms (30 to 70 ms, within one frame).");
        }

        int present = HudFlickerModel.Bit(HudFlickerSurface.Vitals) | HudFlickerModel.Bit(HudFlickerSurface.Radar);
        var only = new HashSet<int>();
        foreach (uint seed in new[] { 1u, 2u, 3u })
        {
            foreach (Flutter flutter in Simulate(new HudFlickerModel(seed), 3600f, Light, present).Flutters)
                only.Add(flutter.Surface);
        }

        check(only.Count == 2 && only.Contains((int)HudFlickerSurface.Vitals) && only.Contains((int)HudFlickerSurface.Radar),
            $"FLK-R5-FLUTTER-DIP: with only the vitals and the radar present, every flutter over 3 seeds and 3600 s is on one of the two and both are drawn (saw {only.Count} surfaces); an absent surface never dips.");
    }

    // FLK-R5-FLUTTER-NONE: with no surface present a flutter is skipped and nothing changes; surfaces that appear later flutter.
    private static void NothingWithoutASurface(Action<bool, string> check)
    {
        var model = new HudFlickerModel(4u);
        Trace none = Simulate(model, 3600f, Light, 0);
        var later = new HudFlickerModel(4u);
        Simulate(later, 100f, Light, 0);
        Trace after = Simulate(later, 400f, Light, All, start: 100f);
        check(none.Flutters.Count == 0 && none.ChangedFrames == 0 && after.Flutters.Count >= 10 && after.Flutters[0].Start - 100f < HudFlickerModel.FlutterGapMax + Frame,
            $"FLK-R5-FLUTTER-NONE: with no surface present 3600 s show no flutter and no change; once surfaces are present the next flutter comes within 20 s ({after.Flutters.Count} in 300 s).");
    }

    // FLK-R5-FLUTTER-SHOWING: the surfaces that show change with time (each one hides for a third of every 27 s, and nothing
    // shows for 50 s of every 200 s); a flutter starts only on a surface that shows then, none starts while nothing shows, and the
    // schedule is the one the full mask gives: the masked run's starts are exactly the full run's starts at which something shows.
    private static void OnlyOnSurfacesThatShow(Action<bool, string> check)
    {
        static int Showing(float now)
        {
            if ((int)(now / 50f) % 4 == 3)
                return 0;
            int mask = 0;
            for (int s = 1; s < Count; s++)
            {
                if (((int)(now / 9f) + s) % 3 != 0)
                    mask |= 1 << s;
            }

            return mask;
        }

        int kept = 0, skipped = 0;
        bool onShowing = true, sameSchedule = true, same = true;
        foreach (uint seed in new[] { 1u, 2u, 3u })
        {
            Trace full = Simulate(new HudFlickerModel(seed), 3600f, Light, All);
            Trace masked = Simulate(new HudFlickerModel(seed), 3600f, Light, 0, showing: Showing);
            var expected = new List<Flutter>();
            foreach (Flutter flutter in full.Flutters)
            {
                if (Showing(flutter.Start) != 0)
                    expected.Add(flutter);
                else
                    skipped++;
            }

            sameSchedule &= expected.Count == masked.Flutters.Count;
            for (int i = 0; i < masked.Flutters.Count && i < expected.Count; i++)
            {
                Flutter flutter = masked.Flutters[i];
                kept++;
                onShowing &= (Showing(flutter.Start) >> flutter.Surface & 1) != 0;
                same &= flutter.Start == expected[i].Start && Near(flutter.Length, expected[i].Length, 1e-4f);
            }
        }

        Console.WriteLine($"FLK-R5-FLUTTER-SHOWING: 3 seeds x 3600 s with a changing mask: {kept} flutters kept, {skipped} skipped because nothing showed when they were due.");
        check(onShowing && sameSchedule && same && kept > 300 && skipped > 30,
            $"FLK-R5-FLUTTER-SHOWING: with the showing surfaces changing over time, every flutter starts on a surface that shows then (got {onShowing}), none starts while nothing shows, and the starts and lengths are the full mask's at every moment something shows (count {sameSchedule}, times {same}; {kept} kept, {skipped} skipped, the next drawn as usual).");
    }

    // FLK-R5-FLUTTER-OFF: the light at 0 has no flutter, ends a running one at once, and its next one comes 10 to 20 s after the light returns.
    private static void NothingAtLightZero(Action<bool, string> check)
    {
        Trace off = Simulate(new HudFlickerModel(6u), 3600f, 0f, All);
        var model = new HudFlickerModel(6u);
        float now = 0f;
        bool down = false;
        for (int i = 0; i < 144 * 60 && !down; i++)
        {
            now = i * Frame;
            model.Step(now, 0f, Light, 1f, All);
            for (int s = 1; s < Count; s++)
                down |= model.Multiplier((HudFlickerSurface)s) < 1f;
        }

        int surface = 0;
        for (int s = 1; s < Count; s++)
            surface |= model.Multiplier((HudFlickerSurface)s) < 1f ? 1 << s : 0;
        model.Step(now + Frame, 0f, 0f, 1f, All);
        bool ones = true;
        for (int s = 0; s < Count; s++)
            ones &= model.Multiplier((HudFlickerSurface)s) == 1f;
        bool reported = model.Changed == surface;
        Trace quiet = Simulate(model, now + 60f, 0f, All, start: now + 2 * Frame);
        float back = now + 70f;
        Trace again = Simulate(model, back + 60f, Light, All, start: back);
        float first = again.Flutters.Count > 0 ? again.Flutters[0].Start - back : -1f;
        check(off.Flutters.Count == 0 && off.ChangedFrames == 0 && down && ones && reported && quiet.ChangedFrames == 0
                && first >= HudFlickerModel.FlutterGapMin - 1e-3f && first <= HudFlickerModel.FlutterGapMax + Frame,
            $"FLK-R5-FLUTTER-OFF: at light 0 there is no flutter in 3600 s; switching the light off mid-flutter puts every multiplier at exactly 1 on that step and reports the surface that was down; nothing follows for 60 s; the first flutter after the light returns starts {first:F2} s later (10 to 20).");
    }

    // FLK-R5-FLUTTER-DEEPEST: 1 - max(hit, insanity dip, flutter dip) on every surface, with a hit and with an insanity burst
    // whose sound is heard as it plays.
    private static void DeepestDipWins(Action<bool, string> check)
    {
        const float hitBrightness = 0.9f;
        float hit = 1f - VisorHudLightPlan.SurfaceAlpha(hitBrightness, Light);
        var allSound = new HudFearFlickerRows.Sound(true);
        var insanitySound = new HudFearFlickerRows.Sound(true);
        var all = new HudFlickerModel(8u, allSound);
        var insanity = new HudFlickerModel(8u, insanitySound);
        var flutter = new HudFlickerModel(8u);
        bool exact = true;
        int flutterWon = 0;
        int insanityWon = 0;
        int hitWon = 0;
        for (int i = 0; i < 144 * 600; i++)
        {
            float now = i * Frame;
            allSound.Now = now;
            insanitySound.Now = now;
            all.Step(now, 1f, Light, hitBrightness, All);
            insanity.Step(now, 1f, Light, 1f, 0);
            flutter.Step(now, 0f, Light, 1f, All);
            for (int s = 1; s < Count; s++)
            {
                float ins = 1f - insanity.Multiplier((HudFlickerSurface)s);
                float flut = 1f - flutter.Multiplier((HudFlickerSurface)s);
                float expected = 1f - Math.Max(hit, Math.Max(ins, flut));
                exact &= Near(all.Multiplier((HudFlickerSurface)s), expected, 1e-6f);
                if (flut > hit && flut > ins)
                    flutterWon++;
                else if (ins > hit && ins >= flut)
                    insanityWon++;
                else
                    hitWon++;
            }
        }

        // A hit deeper than the flutter and the insanity dips takes every surface on every step, whatever else runs.
        const float deepBrightness = 0.3f;
        float deep = VisorHudLightPlan.SurfaceAlpha(deepBrightness, Light);
        var deepestSound = new HudFearFlickerRows.Sound(true);
        var deepest = new HudFlickerModel(8u, deepestSound);
        bool hitAlways = true;
        for (int i = 0; i < 144 * 120; i++)
        {
            deepestSound.Now = i * Frame;
            deepest.Step(i * Frame, 1f, Light, deepBrightness, All);
            for (int s = 1; s < Count; s++)
                hitAlways &= Near(deepest.Multiplier((HudFlickerSurface)s), deep, 1e-6f);
        }

        check(exact && flutterWon > 0 && insanityWon > 0 && hitWon > 0 && hitAlways,
            $"FLK-R5-FLUTTER-DEEPEST: over 600 s at insanity 1 with a hit of display brightness {hitBrightness} (alpha dip {hit:F3}) every surface is 1 - max(hit, insanity dip, flutter dip) on every step ({flutterWon} surface steps where the flutter was deepest, {insanityWon} the insanity burst, {hitWon} the hit), and a hit of brightness {deepBrightness} (alpha {deep:F3}) takes every surface on every step of 120 s over both.");
    }

    // FLK-R5-FLUTTER-SEED: one seed and the same step times give bit-identical output; another seed differs; a reset replays the seed.
    private static void SameSeedSameOutput(Action<bool, string> check)
    {
        var a = new HudFlickerModel(41u);
        var b = new HudFlickerModel(41u);
        var c = new HudFlickerModel(42u);
        bool identical = true;
        bool differs = false;
        float now = 0f;
        int steps = 0;
        for (int i = 0; i < 400000; i++)
        {
            now += 0.003f + (i * 7919 % 13) * 0.0009f;
            float x = 0.2f + 0.8f * (0.5f + 0.5f * (float)Math.Sin(now * 0.05));
            float brightness = i % 997 < 30 ? 0.6f : 1f;
            a.Step(now, x, Light, brightness, All);
            b.Step(now, x, Light, brightness, All);
            c.Step(now, x, Light, brightness, All);
            for (int s = 0; s < Count; s++)
            {
                float ma = a.Multiplier((HudFlickerSurface)s);
                identical &= BitConverter.SingleToInt32Bits(ma) == BitConverter.SingleToInt32Bits(b.Multiplier((HudFlickerSurface)s));
                differs |= ma != c.Multiplier((HudFlickerSurface)s);
            }

            identical &= a.Changed == b.Changed;
            steps++;
        }

        var again = new HudFlickerModel(41u);
        again.Step(1f, 0f, Light, 1f, All);
        again.Reset(43u);
        again.Reset(41u);
        Trace replay = Simulate(again, 600f, Light, All);
        Trace fresh = Simulate(new HudFlickerModel(41u), 600f, Light, All);
        bool restarted = replay.Flutters.Count == fresh.Flutters.Count && fresh.Flutters.Count > 20;
        for (int i = 0; restarted && i < fresh.Flutters.Count; i++)
            restarted &= replay.Flutters[i].Start == fresh.Flutters[i].Start && replay.Flutters[i].Surface == fresh.Flutters[i].Surface;
        check(identical && differs && restarted,
            $"FLK-R5-FLUTTER-SEED: two models with one seed give bit-identical multipliers and changes over {steps} irregular steps, with flutters, a hit and a changing insanity; another seed differs; a model reset to the seed replays its flutters ({fresh.Flutters.Count} in 600 s).");
    }

    // HudFlicker.Step's gate over the model: while the frame does not draw, the local player is dead or absent or the HUD is
    // hidden, it clears once, to a new seed, and does nothing more.
    private sealed class Driver
    {
        internal readonly HudFlickerModel Model = new HudFlickerModel(5u);
        private bool _clean = true;
        private uint _seeds;

        /// <summary>How many times the driver cleared the model.</summary>
        internal int Clears => (int)_seeds;

        internal void Step(float now, bool drives, bool alive, bool visible)
        {
            if (!drives || !alive || !visible)
            {
                if (!_clean)
                    Model.Reset(5u + ++_seeds * 0x9E3779B9u);
                _clean = true;
                return;
            }

            _clean = false;
            Model.Step(now, 0f, Light, 1f, All);
        }

        internal bool Down()
        {
            for (int s = 1; s < Count; s++)
            {
                if (Model.Multiplier((HudFlickerSurface)s) < 1f)
                    return true;
            }

            return false;
        }
    }

    // FLK-R5-FLUTTER-CLEAR: no flutter while dead, hidden or without the frame; a flutter running then ends at once and the
    // schedule starts over on return.
    private static void DriverClearsOnDeathAndHidden(Action<bool, string> check)
    {
        foreach (string reason in new[] { "dead", "hidden", "not drawing" })
        {
            var driver = new Driver();
            float now = 0f;
            bool down = false;
            for (int i = 0; i < 144 * 90 && !down; i++)
            {
                now = i * Frame;
                driver.Step(now, true, true, true);
                down = driver.Down();
            }

            bool ended = down;
            driver.Step(now + Frame, reason != "not drawing", reason != "dead", reason != "hidden");
            bool cleared = !driver.Down() && driver.Model.Changed != 0;
            bool quiet = true;
            for (int i = 2; i < 144 * 60; i++)
            {
                driver.Step(now + i * Frame, reason != "not drawing", reason != "dead", reason != "hidden");
                quiet &= !driver.Down();
            }

            float back = now + 70f;
            float first = -1f;
            for (int i = 0; i < 144 * 30 && first < 0f; i++)
            {
                driver.Step(back + i * Frame, true, true, true);
                if (driver.Down())
                    first = i * Frame;
            }

            bool early = first < HudFlickerModel.FlutterGapMin - 1e-3f;
            check(ended && cleared && quiet && driver.Clears == 1 && !early && first <= HudFlickerModel.FlutterGapMax + Frame,
                $"FLK-R5-FLUTTER-CLEAR: with the player {reason}, a flutter running then is gone on the next step, the model clears once and 60 s show no flutter, and after the return the first flutter comes {first:F2} s later (10 to 20).");
        }
    }
}
