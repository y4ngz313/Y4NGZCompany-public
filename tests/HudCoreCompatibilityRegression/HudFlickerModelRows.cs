using System;
using System.Collections.Generic;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;
using Sound = HudFearFlickerRows.Sound;

// The insanity half of the Immersive frame's HUD flicker, on the pure model (HudFlickerModel): nothing below 0.4, bursts
// due more often and deeper as insanity rises, never periodic, mostly at full brightness, surfaces that do not dip as one
// slab, the deeper of a hit and an insanity dip winning, the switch off, determinism from the seed and the numbers at 0.4
// and 1. Each due burst plays the burst sound picked for its drawn dip count, and its dips are that sound's table where the
// sound stand-in (HudFearFlickerRows.Sound) says it is heard, cut at the clip's end; the fear loop takes over from them, a
// sound that does not load dips nothing, and the dropout's lead-in stays silent and drawn. Every row steps the model by
// hand with no surface present, so no flutter runs (HudFlutterRows has it); a trace keeps the bursts, the sound each
// played and each surface's dips. Every message starts with its row id.
internal static class HudFlickerModelRows
{
    private const int Count = HudFlickerModel.SurfaceCount;
    private const float Frame = 1f / 144f;
    private const float Milli = 0.001f;
    private const float Light = 1f; // the light's strength the rows run at

    // One dip of one surface: when it began, how long it lasted, how deep (1 - the multiplier), and the burst it belongs to.
    private sealed class Dip
    {
        internal float Start;
        internal float Length;
        internal float Depth;
        internal int Burst;
        internal float Delay; // from the burst's start to this dip's
        internal bool First; // the surface's first dip of its burst
    }

    private sealed class Trace
    {
        internal readonly List<float> BurstStarts = new List<float>();
        internal readonly List<int> Picks = new List<int>(); // each burst's sound (HudSoundDips.Burst index), -1 for none played
        internal readonly List<Dip>[] Dips = new List<Dip>[Count];
        internal readonly int[] Bright = new int[Count]; // frames at exactly 1
        internal int Frames;
        internal int Bursts;
        internal int ChangedFrames;
        internal bool Looped; // a burst sound was played looping

        internal Trace()
        {
            for (int s = 0; s < Count; s++)
                Dips[s] = new List<Dip>();
        }

        internal double Share(int surface) => (double)Bright[surface] / Frames;
    }

    internal static void Run(Action<bool, string> check)
    {
        NothingBelowTheOnset(check);
        RisesWithInsanity(check);
        NeverPeriodic(check);
        MostlyFullBrightness(check);
        SurfacesDoNotDipAsOneSlab(check);
        DeeperDipWinsAgainstAHit(check);
        OffAndCleared(check);
        SameSeedSameOutput(check);
        NumbersAtTheOnset(check);
        NumbersAtFullInsanity(check);
        PicksByDipCount(check);
        DipsFollowTheSound(check);
        StoppedBeforeHeard(check);
        FearLoopTakesOver(check);
        MissingSound(check);
        LeadInStaysSilent(check);
    }

    private static Trace Simulate(HudFlickerModel model, float insanity, bool on, float seconds, float step, float hit = 0f, Sound sound = null)
    {
        var trace = new Trace();
        int steps = (int)(seconds / step);
        var open = new bool[Count];
        var start = new float[Count];
        var deepest = new float[Count];
        var burstOf = new int[Count];
        var lastBurst = new int[Count];
        for (int s = 0; s < Count; s++)
            lastBurst[s] = -1;

        for (int i = 0; i < steps; i++)
        {
            float now = i * step;
            int before = model.Bursts;
            int played = sound != null ? sound.Played(HudVoice.Burst) : 0;
            if (sound != null)
                sound.Now = now;
            model.Step(now, insanity, on ? Light : 0f, hit > 0f ? 1f - hit : 1f, 0);
            if (model.Bursts != before)
            {
                trace.BurstStarts.Add(now);
                bool sounded = sound != null && sound.Played(HudVoice.Burst) != played && sound.Playing(HudVoice.Burst);
                trace.Picks.Add(sounded ? sound.Clip(HudVoice.Burst) - HudSound.InsanityBurst1a : -1);
                trace.Looped |= sounded && sound.Looping(HudVoice.Burst);
            }

            if (model.Changed != 0)
                trace.ChangedFrames++;
            trace.Frames++;
            for (int s = 1; s < Count; s++)
            {
                float m = model.Multiplier((HudFlickerSurface)s);
                if (m == 1f)
                    trace.Bright[s]++;
                if (m < 1f)
                {
                    if (!open[s])
                    {
                        open[s] = true;
                        start[s] = now;
                        deepest[s] = 0f;
                        burstOf[s] = model.Bursts - 1;
                    }

                    deepest[s] = Math.Max(deepest[s], 1f - m);
                }
                else if (open[s])
                {
                    open[s] = false;
                    var dip = new Dip { Start = start[s], Length = now - start[s], Depth = deepest[s], Burst = burstOf[s] };
                    dip.First = dip.Burst != lastBurst[s];
                    lastBurst[s] = dip.Burst;
                    dip.Delay = dip.Burst >= 0 ? start[s] - trace.BurstStarts[dip.Burst] : 0f;
                    trace.Dips[s].Add(dip);
                }
            }
        }

        trace.Bursts = model.Bursts;
        return trace;
    }

    // A run whose burst sounds play and are heard as they play.
    private static Trace Heard(uint seed, float insanity, float seconds, float step, float hit = 0f)
    {
        var sound = new Sound(true);
        return Simulate(new HudFlickerModel(seed, sound), insanity, true, seconds, step, hit, sound);
    }

    private static float Mean(List<float> values)
    {
        double sum = 0;
        foreach (float value in values)
            sum += value;
        return values.Count == 0 ? 0f : (float)(sum / values.Count);
    }

    private static List<float> Gaps(List<float> starts)
    {
        var gaps = new List<float>();
        for (int i = 1; i < starts.Count; i++)
            gaps.Add(starts[i] - starts[i - 1]);
        return gaps;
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

    private static bool Near(float actual, float expected, float tolerance = 1e-6f) => Math.Abs(actual - expected) <= tolerance;

    private static float Lowest(HudFlickerModel model)
    {
        float lowest = 1f;
        for (int s = 1; s < Count; s++)
            lowest = Math.Min(lowest, model.Multiplier((HudFlickerSurface)s));
        return lowest;
    }

    private static bool AllOne(HudFlickerModel model)
    {
        for (int s = 0; s < Count; s++)
        {
            if (model.Multiplier((HudFlickerSurface)s) != 1f)
                return false;
        }

        return true;
    }

    // A position in the table's longest dip that every surface's delay (at most 6 curve indices) still reads inside it.
    private static int InLongestDip(HudSoundDipTable table)
    {
        int longest = 0;
        for (int i = 1; i < table.Count; i++)
        {
            if (table.EndCs(i) - table.StartCs(i) > table.EndCs(longest) - table.StartCs(longest))
                longest = i;
        }

        return HudFearFlickerRows.Sample(table, table.StartCs(longest) + (table.EndCs(longest) - table.StartCs(longest) + 6) / 2);
    }

    // FLK-R5-OFF: below 0.4 (and not a number) nothing at all: no burst, no multiplier below 1, no change reported.
    private static void NothingBelowTheOnset(Action<bool, string> check)
    {
        foreach (float x in new[] { 0f, 0.2f, 0.39f, 0.3999f, -1f, float.NaN })
        {
            Trace trace = Simulate(new HudFlickerModel(5u), x, true, 120f, Frame);
            bool bright = true;
            for (int s = 1; s < Count; s++)
                bright &= trace.Bright[s] == trace.Frames && trace.Dips[s].Count == 0;
            check(trace.Bursts == 0 && bright && trace.ChangedFrames == 0,
                $"FLK-R5-OFF: at insanity {x} over 120 s at 144 fps there is no burst, every surface is at exactly 1 on all {trace.Frames} frames and no change is reported.");
        }
    }

    // FLK-R5-RISE: the burst rate and the mean depth of the burst sounds' dips rise with insanity.
    private static void RisesWithInsanity(Action<bool, string> check)
    {
        float[] levels = { 0.4f, 0.6f, 0.8f, 1f };
        var bursts = new int[levels.Length];
        var depth = new float[levels.Length];
        for (int i = 0; i < levels.Length; i++)
        {
            Trace trace = Heard(21u, levels[i], 600f, Frame);
            bursts[i] = trace.Bursts;
            var depths = new List<float>();
            foreach (Dip dip in trace.Dips[(int)HudFlickerSurface.Vitals])
                depths.Add(dip.Depth);
            depth[i] = Mean(depths);
        }

        bool rising = true;
        for (int i = 1; i < levels.Length; i++)
            rising &= bursts[i] > bursts[i - 1] && depth[i] > depth[i - 1];
        check(rising,
            $"FLK-R5-RISE: over 600 s the burst count ({string.Join(", ", bursts)}) and the vitals' mean dip depth ({string.Join(", ", depth)}) both rise strictly through insanity 0.4, 0.6, 0.8 and 1.");
    }

    // FLK-R5-APERIODIC: no two bursts are placed on a fixed beat.
    private static void NeverPeriodic(Action<bool, string> check)
    {
        foreach (float x in new[] { 1f, 0.7f })
        {
            foreach (uint seed in new[] { 1u, 2u, 3u })
            {
                Trace trace = Simulate(new HudFlickerModel(seed), x, true, 60f, Frame);
                List<float> gaps = Gaps(trace.BurstStarts);
                float spread = gaps.Count > 0 ? Max(gaps) - Min(gaps) : 0f;
                var distinct = new HashSet<float>(gaps);
                check(gaps.Count >= 5 && distinct.Count > 1 && spread >= 0.3f,
                    $"FLK-R5-APERIODIC: at insanity {x}, seed {seed}, the {gaps.Count} start-to-start gaps over 60 s are not all equal and spread {spread:F2} s (at least 0.3).");
            }
        }
    }

    // FLK-R5-BRIGHT: at insanity 1, the burst sounds heard as they play, every surface is at exactly 1 on at least 80 % of
    // frames.
    private static void MostlyFullBrightness(Action<bool, string> check)
    {
        float lowest = 1f;
        double sum = 0;
        int seen = 0;
        foreach (uint seed in new[] { 1u, 2u, 3u, 4u, 5u, 6u })
        {
            Trace trace = Heard(seed, 1f, 600f, Frame);
            for (int s = 1; s < Count; s++)
            {
                double share = trace.Share(s);
                lowest = Math.Min(lowest, (float)share);
                sum += share;
                seen++;
            }
        }

        Console.WriteLine($"FLK-R5-BRIGHT: at insanity 1 over 600 s and 6 seeds every surface is at full brightness on {sum / seen:P1} of frames on average, {lowest:P1} at the lowest.");
        check(lowest >= 0.8f, $"FLK-R5-BRIGHT: at insanity 1 every surface is at exactly 1 on at least 80 % of frames over 600 s for 6 seeds (lowest {lowest:P1}).");
    }

    // FLK-R5-SLAB: within a burst the surfaces start at different moments: each surface's first dip starts between 0 and
    // 60 ms after the burst sound's first dip is heard.
    private static void SurfacesDoNotDipAsOneSlab(Action<bool, string> check)
    {
        Trace trace = Heard(4u, 1f, 120f, Milli);
        int bursts = trace.BurstStarts.Count;
        bool within = true;
        int apart = 0;
        for (int b = 0; b < bursts - 1; b++)
        {
            int pick = trace.Picks[b];
            within &= pick >= 0;
            if (pick < 0)
                continue;

            HudSoundDipTable table = HudSoundDips.Burst(pick);
            float first = HudFearFlickerRows.Sample(table, table.StartCs(0)) / (float)table.Frequency;
            var starts = new List<float>();
            for (int s = 1; s < Count; s++)
            {
                foreach (Dip dip in trace.Dips[s])
                {
                    if (dip.Burst == b && dip.First)
                        starts.Add(dip.Delay - first);
                }
            }

            within &= starts.Count == Count - 1 && Min(starts) >= -Milli && Max(starts) <= HudFlickerModel.SurfaceDelayMax + 2 * Milli;
            var distinct = new HashSet<float>(starts);
            if (distinct.Count > 1 && Max(starts) - Min(starts) >= 0.01f)
                apart++;
        }

        check(bursts > 30 && within && apart >= (bursts - 1) * 9 / 10,
            $"FLK-R5-SLAB: over {bursts} bursts at insanity 1 every surface's first dip starts between 0 and 60 ms after its burst sound's first dip is heard, and in {apart} of {bursts - 1} bursts the surfaces' starts differ by at least 10 ms.");
    }

    // FLK-R5-HIT: 1 - max(hit dip, insanity dip) on every surface: the deeper one wins, and neither stacks on the other. The
    // hit dip is the alpha dip that shows the hit's display brightness under the light.
    private static void DeeperDipWinsAgainstAHit(Action<bool, string> check)
    {
        const float brightness = 0.8f;
        float hit = 1f - VisorHudLightPlan.SurfaceAlpha(brightness, Light);
        var withSound = new Sound(true);
        var twinSound = new Sound(true);
        var with = new HudFlickerModel(8u, withSound);
        var twin = new HudFlickerModel(8u, twinSound);
        bool exact = true;
        int insanityWon = 0;
        int hitWon = 0;
        for (int i = 0; i < 144 * 120; i++)
        {
            float now = i * Frame;
            withSound.Now = now;
            twinSound.Now = now;
            with.Step(now, 1f, Light, brightness, 0);
            twin.Step(now, 1f, Light, 1f, 0);
            for (int s = 1; s < Count; s++)
            {
                float insanity = 1f - twin.Multiplier((HudFlickerSurface)s);
                float expected = 1f - Math.Max(hit, insanity);
                exact &= Math.Abs(with.Multiplier((HudFlickerSurface)s) - expected) < 1e-6f;
                if (insanity > hit)
                    insanityWon++;
                else
                    hitWon++;
            }
        }

        var alone = new HudFlickerModel(8u);
        alone.Step(0f, 0f, Light, 0.65f, 0);
        float aloneAlpha = VisorHudLightPlan.SurfaceAlpha(0.65f, Light);
        bool hitAlone = true;
        for (int s = 1; s < Count; s++)
            hitAlone &= Math.Abs(alone.Multiplier((HudFlickerSurface)s) - aloneAlpha) < 1e-6f;
        check(exact && insanityWon > 0 && hitWon > 0 && hitAlone && alone.Multiplier(HudFlickerSurface.None) == 1f,
            $"FLK-R5-HIT: against a constant hit brightness of {brightness} (alpha dip {hit:F3}) every surface is 1 - max(hit, its insanity dip) on every frame of 120 s at insanity 1 ({insanityWon} surface frames where the insanity dip was deeper, {hitWon} where the hit was), and a hit alone is SurfaceAlpha(brightness) on every surface but None.");
    }

    // FLK-R5-OFFSWITCH and FLK-R5-CLEAR: the Light key at 0 ends the flicker at once, its burst sound stopped, and a clear
    // ends a dip at once, both voices stopped.
    private static void OffAndCleared(Action<bool, string> check)
    {
        Trace off = Simulate(new HudFlickerModel(9u), 1f, false, 60f, Frame);
        bool quiet = off.Bursts == 0 && off.ChangedFrames == 0;
        for (int s = 1; s < Count; s++)
            quiet &= off.Bright[s] == off.Frames;
        check(quiet, "FLK-R5-OFFSWITCH: with the flicker switched off (Light 0) at insanity 1, 60 s show no burst and every surface at exactly 1.");

        var sound = new Sound(true);
        var model = new HudFlickerModel(9u, sound);
        float now = 0f;
        bool down = false;
        for (int i = 0; i < 144 * 60 && !down; i++)
        {
            now = i * Frame;
            sound.Now = now;
            model.Step(now, 1f, Light, 1f, 0);
            down = model.Multiplier(HudFlickerSurface.Vitals) < 1f;
        }

        int bursts = model.Bursts;
        int stops = sound.Stopped(HudVoice.Burst);
        sound.Now = now + Frame;
        model.Step(now + Frame, 1f, 0f, 1f, 0);
        bool ones = AllOne(model);
        bool silenced = sound.Stopped(HudVoice.Burst) == stops + 1 && !sound.Playing(HudVoice.Burst);
        bool reported = (model.Changed & HudFlickerModel.Bit(HudFlickerSurface.Vitals)) != 0;
        Trace after = Simulate(model, 1f, false, 10f, Frame, sound: sound);
        check(down && ones && silenced && reported && after.Bursts == bursts && after.ChangedFrames == 0,
            "FLK-R5-OFFSWITCH: switching the flicker off in the middle of a dip puts every multiplier back to exactly 1 on that step, stops the burst sound, reports the surfaces that changed, and nothing starts again.");

        var dippingSound = new Sound(true);
        var dipping = new HudFlickerModel(10u, dippingSound);
        bool inDip = false;
        for (int i = 0; i < 144 * 60 && !inDip; i++)
        {
            dippingSound.Now = i * Frame;
            dipping.Step(i * Frame, 1f, Light, 1f, 0);
            inDip = dipping.Multiplier(HudFlickerSurface.Vitals) < 1f;
        }

        int expected = 0;
        for (int s = 1; s < Count; s++)
            expected |= dipping.Multiplier((HudFlickerSurface)s) < 1f ? 1 << s : 0;
        int burstStops = dippingSound.Stopped(HudVoice.Burst);
        int fearStops = dippingSound.Stopped(HudVoice.Fear);
        int reset = dipping.Reset(77u);
        int changedByReset = dipping.Changed;
        bool cleared = AllOne(dipping) && dippingSound.Stopped(HudVoice.Burst) == burstStops + 1
            && dippingSound.Stopped(HudVoice.Fear) == fearStops + 1;
        Trace calm = Simulate(dipping, 0f, true, 30f, Frame, sound: dippingSound);
        check(inDip && cleared && reset == expected && changedByReset == reset && calm.Bursts == 0 && calm.ChangedFrames == 0,
            "FLK-R5-CLEAR: a clear (death, the HUD hiding, a revive, a round's end) in the middle of a dip puts every multiplier back to exactly 1, stops both voices, reports the surfaces that were down, forgets the bursts and starts quiet.");
    }

    // FLK-R5-SEED: the same seed, the same step times and the sounds heard alike give the same output; another seed does
    // not.
    private static void SameSeedSameOutput(Action<bool, string> check)
    {
        var aSound = new Sound(true);
        var bSound = new Sound(true);
        var cSound = new Sound(true);
        var a = new HudFlickerModel(31u, aSound);
        var b = new HudFlickerModel(31u, bSound);
        var c = new HudFlickerModel(32u, cSound);
        bool identical = true;
        bool differs = false;
        bool restarted = true;
        float now = 0f;
        var seq = new List<float>();
        for (int i = 0; i < 40000; i++)
        {
            now += 0.003f + (i * 7919 % 13) * 0.0009f;
            float x = 0.3f + 0.7f * (0.5f + 0.5f * (float)Math.Sin(now * 0.05));
            bool hit = i % 997 < 30;
            float hitBrightness = hit ? 0.6f : 1f;
            aSound.Now = now;
            bSound.Now = now;
            cSound.Now = now;
            a.Step(now, x, Light, hitBrightness, 0);
            b.Step(now, x, Light, hitBrightness, 0);
            c.Step(now, x, Light, hitBrightness, 0);
            for (int s = 0; s < Count; s++)
            {
                float ma = a.Multiplier((HudFlickerSurface)s);
                identical &= BitConverter.SingleToInt32Bits(ma) == BitConverter.SingleToInt32Bits(b.Multiplier((HudFlickerSurface)s));
                differs |= ma != c.Multiplier((HudFlickerSurface)s);
                seq.Add(ma);
            }

            identical &= a.Changed == b.Changed;
        }

        // A model reset to the seed replays the seed's run.
        var againSound = new Sound(true);
        var freshSound = new Sound(true);
        var again = new HudFlickerModel(31u, againSound);
        again.Step(0.5f, 1f, Light, 1f, 0);
        again.Reset(31u);
        var fresh = new HudFlickerModel(31u, freshSound);
        for (int i = 0; i < 5000; i++)
        {
            float t = 1f + i * Frame;
            againSound.Now = t;
            freshSound.Now = t;
            again.Step(t, 0.9f, Light, 1f, 0);
            fresh.Step(t, 0.9f, Light, 1f, 0);
            for (int s = 0; s < Count; s++)
                restarted &= again.Multiplier((HudFlickerSurface)s) == fresh.Multiplier((HudFlickerSurface)s);
        }

        check(identical && differs && restarted && a.Bursts > 20,
            $"FLK-R5-SEED: two models with one seed give bit-identical multipliers and changes on {seq.Count} values over irregular step times and a changing insanity ({a.Bursts} bursts); another seed differs; a model reset to the seed replays the seed's run.");
    }

    // FLK-R5-ONSET: at insanity 0.4 a burst about every 8 s, each gap inside the jitter's span; every burst plays a sound of
    // the dip count 1 (1b or 2a, both drawn); the vitals show at most that sound's dips, none longer than its longest
    // (120 ms); the deepest surface of each burst is 20 to 30 % deep times its share (the depth at r 0).
    private static void NumbersAtTheOnset(Action<bool, string> check)
    {
        Trace trace = Heard(12u, 0.4f, 600f, Milli);
        List<Dip> dips = trace.Dips[(int)HudFlickerSurface.Vitals];
        var lengths = new List<float>();
        foreach (Dip dip in dips)
            lengths.Add(dip.Length);
        List<float> gaps = Gaps(trace.BurstStarts);

        int one = HudSoundDips.PickBurst(1, 0f);
        int other = HudSoundDips.PickBurst(1, 0.9999f);
        bool picks = true;
        bool counts = true;
        var played = new HashSet<int>();
        var deepest = new List<float>();
        for (int b = 0; b < trace.Bursts - 1; b++)
        {
            int pick = trace.Picks[b];
            picks &= pick == one || pick == other;
            played.Add(pick);
            if (pick < 0)
                continue;

            int count = 0;
            foreach (Dip dip in dips)
                count += dip.Burst == b ? 1 : 0;
            counts &= count >= 1 && count <= HudSoundDips.Burst(pick).Count;
            float top = 0f;
            for (int s = 1; s < Count; s++)
            {
                foreach (Dip dip in trace.Dips[s])
                {
                    if (dip.Burst == b)
                        top = Math.Max(top, dip.Depth);
                }
            }

            deepest.Add(top);
        }

        check(trace.Bursts >= 55 && trace.Bursts <= 95 && picks && played.Count == 2 && counts
                && Mean(gaps) > 7f && Mean(gaps) < 9f && Min(gaps) >= 8f * HudFlickerModel.GapJitterMin - 0.07f && Max(gaps) <= 8f * HudFlickerModel.GapJitterMax + 0.07f
                && Max(lengths) <= 0.12f + 2 * Milli
                && Min(deepest) >= HudFlickerModel.DepthMinAtOnset * HudFlickerModel.ShareMin - 1e-4f && Max(deepest) <= HudFlickerModel.DepthMaxAtOnset + 1e-4f,
            $"FLK-R5-ONSET: at insanity 0.4 over 600 s: {trace.Bursts} bursts, mean gap {Mean(gaps):F2} s within 6 to 10 s (range {Min(gaps):F2} to {Max(gaps):F2}), every one the sound {one} or {other} (picks {picks}, both {played.Count == 2}), the vitals at most its dips (counts {counts}), each at most {Max(lengths) * 1000:F0} ms, deepest surface per burst {Min(deepest):P0} to {Max(deepest):P0}.");
    }

    // FLK-R5-FULL: at insanity 1, a burst every 1.5 to 2.5 s, each a sound whose dips the vitals show (1 to 4, at most the
    // sound's), each 40 to 120 ms, the deepest at most 0.8.
    private static void NumbersAtFullInsanity(Action<bool, string> check)
    {
        Trace trace = Heard(13u, 1f, 600f, Milli);
        List<Dip> dips = trace.Dips[(int)HudFlickerSurface.Vitals];
        var perBurst = new int[trace.Bursts];
        var lengths = new List<float>();
        foreach (Dip dip in dips)
        {
            perBurst[dip.Burst]++;
            lengths.Add(dip.Length);
        }

        bool counts = true;
        int fewest = int.MaxValue;
        int most = 0;
        for (int b = 0; b < trace.Bursts - 1; b++)
        {
            int pick = trace.Picks[b];
            counts &= pick >= 0 && perBurst[b] >= 1 && perBurst[b] <= HudSoundDips.Burst(Math.Max(pick, 0)).Count;
            fewest = Math.Min(fewest, perBurst[b]);
            most = Math.Max(most, perBurst[b]);
        }

        float deepest = 0f;
        for (int s = 1; s < Count; s++)
        {
            foreach (Dip dip in trace.Dips[s])
                deepest = Math.Max(deepest, dip.Depth);
        }

        List<float> gaps = Gaps(trace.BurstStarts);
        check(counts && most == 4
                && Min(gaps) >= 1.5f - 0.005f && Max(gaps) <= 2.5f + 0.005f && Mean(gaps) > 1.9f && Mean(gaps) < 2.1f
                && Max(lengths) <= 0.1215f && deepest <= 0.8f + 1e-4f && deepest >= 0.7f,
            $"FLK-R5-FULL: at insanity 1 over 600 s: {trace.Bursts} bursts of {fewest} to {most} vitals dips (each at most its sound's), start to start {Min(gaps):F2} to {Max(gaps):F2} s (mean {Mean(gaps):F2}), each dip {Min(lengths) * 1000:F0} to {Max(lengths) * 1000:F0} ms, deepest {deepest:F2}.");
    }

    // FLK-R5-PICK: every burst plays, once and not looping, the burst sound PickBurst gives for the burst's drawn dip count
    // (DipCount at the insanity's r): n 1 at insanity 0.4, 2 or 3 at 0.7, 2 to 5 at 1; over 600 s each, every n from 1 to 5
    // is drawn and each of the sounds nearest it plays.
    private static void PicksByDipCount(Action<bool, string> check)
    {
        const uint seed = 14u;
        var seen = new bool[HudFlickerModel.MaxDips + 1, HudSoundDips.BurstCount];
        var drawn = new int[HudFlickerModel.MaxDips + 1];
        bool nearest = true;
        bool looped = false;
        int bursts = 0;
        foreach (float insanity in new[] { 0.4f, 0.7f, 1f })
        {
            Trace trace = Heard(seed, insanity, 600f, Frame);
            float r = HudFlickerModel.Rise(insanity);
            looped |= trace.Looped;
            for (int b = 0; b < trace.Picks.Count; b++)
            {
                int n = HudFlickerModel.DipCount(seed, b, r);
                int pick = trace.Picks[b];
                nearest &= n >= 1 && n <= HudFlickerModel.MaxDips && pick >= 0
                    && (pick == HudSoundDips.PickBurst(n, 0f) || pick == HudSoundDips.PickBurst(n, 0.9999f));
                if (!nearest)
                    continue;

                seen[n, pick] = true;
                drawn[n]++;
                bursts++;
            }
        }

        bool every = true;
        for (int n = 1; n <= HudFlickerModel.MaxDips; n++)
            every &= drawn[n] > 0 && seen[n, HudSoundDips.PickBurst(n, 0f)] && seen[n, HudSoundDips.PickBurst(n, 0.9999f)];
        check(nearest && every && !looped && bursts > 300,
            $"FLK-R5-PICK: over {bursts} bursts at insanity 0.4, 0.7 and 1 every burst plays, once and not looping, a sound PickBurst gives for its drawn dip count (nearest {nearest}, looped {looped}); dip counts 1 to 5 were drawn {drawn[1]}, {drawn[2]}, {drawn[3]}, {drawn[4]} and {drawn[5]} times and both sounds nearest each played (every {every}).");
    }

    // FLK-R5-DIPS and FLK-R5-CUT: each burst sound (all six) heard at every curve index of its clip and on past its end:
    // each surface shows the picked sound's table at what is heard less its own delay, at its own share and the insanity's
    // depth, while what is heard is short of the clip's end; from the end on every surface is at 1, a delayed surface still
    // inside a dip included, and the burst is over (heard short of the end again, nothing dips). A burst whose voice stops
    // after it was heard is over at once too.
    private static void DipsFollowTheSound(Action<bool, string> check)
    {
        const float insanity = 1f;
        float r = HudFlickerModel.Rise(insanity);
        var sound = new Sound(false);
        var model = new HudFlickerModel(15u, sound);
        float now = 0f;
        var tested = new bool[HudSoundDips.BurstCount];
        bool matches = true;
        bool over = true;
        int cuts = 0;
        int dipped = 0;
        for (int b = 0; b < 200 && Array.IndexOf(tested, false) >= 0; b++)
        {
            int played = sound.Played(HudVoice.Burst);
            while (sound.Played(HudVoice.Burst) == played)
            {
                model.Step(now, insanity, Light, 1f, 0);
                now += Frame;
            }

            HudSound clip = sound.Clip(HudVoice.Burst);
            HudSoundDipTable table = Sound.Table(clip);
            tested[clip - HudSound.InsanityBurst1a] = true;
            for (int cs = 0; ; cs++)
            {
                int p = HudFearFlickerRows.Sample(table, cs);
                sound.Hear(HudVoice.Burst, p);
                model.Step(now, insanity, Light, 1f, 0);
                now += Frame;
                for (int s = 1; s < Count; s++)
                {
                    var surface = (HudFlickerSurface)s;
                    float level = table.LevelAt(p - (int)(model.BurstDelay(surface) * table.Frequency));
                    float expected = p < table.Samples ? 1f - HudFearFlickerRows.Depth(level, r) * model.BurstShare(surface) : 1f;
                    matches &= Near(model.Multiplier(surface), expected);
                    dipped += model.Multiplier(surface) < 1f ? 1 : 0;
                    cuts += p >= table.Samples && level >= 0f ? 1 : 0;
                }

                if (p >= table.Samples + table.Frequency / 10)
                    break;
            }

            sound.Hear(HudVoice.Burst, InLongestDip(table));
            model.Step(now, insanity, Light, 1f, 0);
            now += Frame;
            over &= AllOne(model);
        }

        bool all = Array.IndexOf(tested, false) < 0;
        check(all && matches && dipped > 0,
            $"FLK-R5-DIPS: each of the six burst sounds (all tested {all}) heard at every curve index of its clip shows, on every surface, the sound's table at what is heard less the surface's delay at its share and the depth at r {r} (matches {matches}, {dipped} surface steps dipped).");

        int playedNow = sound.Played(HudVoice.Burst);
        while (sound.Played(HudVoice.Burst) == playedNow)
        {
            model.Step(now, insanity, Light, 1f, 0);
            now += Frame;
        }

        sound.Hear(HudVoice.Burst, InLongestDip(Sound.Table(sound.Clip(HudVoice.Burst))));
        model.Step(now, insanity, Light, 1f, 0);
        now += Frame;
        bool heard = Lowest(model) < 1f;
        sound.Silence(HudVoice.Burst);
        model.Step(now, insanity, Light, 1f, 0);
        bool stopped = AllOne(model);
        check(cuts > 0 && over && heard && stopped,
            $"FLK-R5-CUT: from a burst sound's end on every surface is at 1, {cuts} surface steps whose delayed reading was still inside a dip included, and the burst is over (heard short of its end again nothing dips: {over}); a burst whose voice stops after it dipped (dipped {heard}) is at 1 the next step ({stopped}).");
    }

    // FLK-R5-STOPPED: a burst whose sound plays but is not heard yet (heard below 0) dips nothing and runs on, no other burst
    // starting, for 3 s at insanity 1; its voice stopping before anything of it was heard ends it that step, and the next
    // burst comes due and plays within the longest gap.
    private static void StoppedBeforeHeard(Action<bool, string> check)
    {
        const float insanity = 1f;
        var sound = new Sound(false);
        var model = new HudFlickerModel(19u, sound);
        float now = 0f;
        while (sound.Played(HudVoice.Burst) == 0)
        {
            model.Step(now, insanity, Light, 1f, 0);
            now += Frame;
        }

        int bursts = model.Bursts;
        bool waiting = true;
        for (int i = 0; i < 144 * 3; i++)
        {
            sound.Hear(HudVoice.Burst, -1 - i);
            model.Step(now, insanity, Light, 1f, 0);
            now += Frame;
            waiting &= AllOne(model) && model.Bursts == bursts && sound.Played(HudVoice.Burst) == 1;
        }

        sound.Silence(HudVoice.Burst);
        float stopped = now;
        float longest = HudFlickerModel.GapFastSeconds * HudFlickerModel.GapJitterMax;
        while (sound.Played(HudVoice.Burst) == 1 && now < stopped + longest + 1f)
        {
            model.Step(now, insanity, Light, 1f, 0);
            now += Frame;
        }

        bool next = sound.Played(HudVoice.Burst) == 2 && model.Bursts == bursts + 1 && now - stopped <= longest + Frame;
        check(waiting && next,
            $"FLK-R5-STOPPED: a burst sound playing but not heard yet dips nothing and runs on for 3 s with no other burst (waiting {waiting}); its voice stopping before it was heard ends the burst, and the next plays {now - stopped:F2} s later, within the longest gap at insanity 1 ({longest:F2} s) (next {next}).");
    }

    // FLK-R5-FEAR: the fear loop takes over from the insanity bursts. The fear becoming visible while a burst sound is heard
    // mid-dip stops the burst voice that step and puts its dips away; while the loop plays (its fade included) bursts stay
    // due (Bursts counts on) but no burst sound plays; the loop's dips take the larger of the fear's r and, with the insanity
    // flicker on, the insanity's (weight 0.2 with insanity 1: r 1; with 0.7: r 0.5; with 0.3, below the onset: r 0); once
    // the loop has faded out, the bursts play again.
    private static void FearLoopTakesOver(Action<bool, string> check)
    {
        HudSoundDipTable loop = HudSoundDips.FearLoop;
        var sound = new Sound(false);
        var model = new HudFlickerModel(16u, sound);
        float now = 0f;
        while (sound.Played(HudVoice.Burst) == 0)
        {
            model.Step(now, 1f, Light, 1f, 0);
            now += Frame;
        }

        sound.Hear(HudVoice.Burst, InLongestDip(Sound.Table(sound.Clip(HudVoice.Burst))));
        model.Step(now, 1f, Light, 1f, 0);
        now += Frame;
        bool burstDipped = Lowest(model) < 1f;
        int burstStops = sound.Stopped(HudVoice.Burst);
        model.Step(now, 1f, Light, 1f, 0, fear: 1f);
        now += Frame;
        bool tookOver = burstDipped && sound.Played(HudVoice.Fear) == 1 && sound.Stopped(HudVoice.Burst) == burstStops + 1
            && !sound.Playing(HudVoice.Burst) && AllOne(model);

        int bursts = model.Bursts;
        int played = sound.Played(HudVoice.Burst);
        for (int i = 0; i < 144 * 30; i++)
        {
            sound.Hear(HudVoice.Fear, HudFearFlickerRows.InDip());
            model.Step(now, 1f, Light, 1f, 0, fear: 1f);
            now += Frame;
        }

        bool held = model.Bursts >= bursts + 10 && sound.Played(HudVoice.Burst) == played;

        int strongest = HudFearFlickerRows.Strongest();
        float level = loop.Level(strongest);
        int delay = model.FearDelay(HudFlickerSurface.Vitals);
        float share = model.FearShare(HudFlickerSurface.Vitals);
        sound.Hear(HudVoice.Fear, (HudFearFlickerRows.Sample(loop, loop.StartCs(strongest)) + delay) % loop.Samples);
        bool larger = true;
        string depths = "";
        foreach (float insanity in new[] { 1f, 0.7f, 0.3f })
        {
            model.Step(now, insanity, Light, 1f, 0, fear: HudFlickerModel.FearVisibleWeight);
            now += Frame;
            float r = insanity >= HudFlickerModel.OnsetInsanity ? HudFlickerModel.Rise(insanity) : 0f;
            float depth = 1f - model.Multiplier(HudFlickerSurface.Vitals);
            larger &= Near(depth, HudFearFlickerRows.Depth(level, r) * share, 1e-5f);
            depths += $" {insanity}: {depth:0.0000} (r {r:0.00})";
        }

        int fearStops = sound.Stopped(HudVoice.Fear);
        float ended = now;
        bool fading = true;
        while (sound.Stopped(HudVoice.Fear) == fearStops && now < ended + 1f)
        {
            model.Step(now, 1f, Light, 1f, 0, fear: 0.1f);
            now += Frame;
            fading &= sound.Played(HudVoice.Burst) == played || sound.Stopped(HudVoice.Fear) != fearStops;
        }

        bool faded = sound.Stopped(HudVoice.Fear) == fearStops + 1 && now - ended >= HudFlickerModel.FearFadeSeconds - 2 * Frame;
        for (int i = 0; i < 144 * 10; i++)
        {
            model.Step(now, 1f, Light, 1f, 0, fear: 0.1f);
            now += Frame;
        }

        bool again = sound.Played(HudVoice.Burst) > played;
        check(tookOver && held && larger && fading && faded && again,
            $"FLK-R5-FEAR: the fear loop starting while a burst sound dips stops the burst voice and its dips that step (took over {tookOver}); over 30 s of the loop {model.Bursts - bursts} bursts came due and no burst sound played (held {held}); the loop's strongest dip on the vitals at weight 0.2 takes the larger r:{depths} (larger {larger}); no burst sound plays through the fade (fading {fading}, faded {faded}) and after it they play again ({again}).");
    }

    // FLK-R5-MISSING: burst sounds that do not load: each due burst is tried once, none dips or changes anything over 120 s
    // at insanity 1, and the bursts come due exactly as in a model whose sounds never play.
    private static void MissingSound(Action<bool, string> check)
    {
        var sound = new Sound(true) { Loads = false };
        Trace missing = Simulate(new HudFlickerModel(17u, sound), 1f, true, 120f, Frame, sound: sound);
        Trace silent = Simulate(new HudFlickerModel(17u), 1f, true, 120f, Frame);
        bool same = missing.BurstStarts.Count == silent.BurstStarts.Count;
        for (int i = 0; same && i < missing.BurstStarts.Count; i++)
            same &= missing.BurstStarts[i] == silent.BurstStarts[i];
        bool bright = missing.ChangedFrames == 0;
        for (int s = 1; s < Count; s++)
            bright &= missing.Bright[s] == missing.Frames;
        check(same && bright && missing.Bursts > 40 && sound.Played(HudVoice.Burst) == missing.Bursts,
            $"FLK-R5-MISSING: with burst sounds that do not load, each of the {missing.Bursts} bursts due over 120 s at insanity 1 is tried once ({sound.Played(HudVoice.Burst)} tries), nothing dips or changes (bright {bright}), and the bursts come due as with no sound at all (same {same}).");
    }

    // FLK-R5-LEADIN: the dropout's lead-in stays drawn and silent: 1.5 s of it at insanity 0.45, at light 1 and 0, play no
    // burst sound, dip in each half second, and give bit-identical multipliers to a model whose sounds never play.
    private static void LeadInStaysSilent(Action<bool, string> check)
    {
        foreach (float light in new[] { 1f, 0f })
        {
            var sound = new Sound(true);
            var with = new HudFlickerModel(18u, sound);
            var silent = new HudFlickerModel(18u);
            bool identical = true;
            var dipped = new bool[3];
            for (int frame = 0; frame * Frame < 1.5f; frame++)
            {
                float t = frame * Frame;
                sound.Now = t;
                with.Step(t, 0.45f, light, 1f, 0, leadIn: true);
                silent.Step(t, 0.45f, light, 1f, 0, leadIn: true);
                for (int s = 0; s < Count; s++)
                {
                    identical &= BitConverter.SingleToInt32Bits(with.Multiplier((HudFlickerSurface)s))
                        == BitConverter.SingleToInt32Bits(silent.Multiplier((HudFlickerSurface)s));
                }

                if (Lowest(with) < 1f)
                    dipped[Math.Min(2, (int)(t / 0.5f))] = true;
            }

            check(identical && dipped[0] && dipped[1] && dipped[2] && sound.Played(HudVoice.Burst) == 0,
                $"FLK-R5-LEADIN: at light {light} 1.5 s of the dropout's lead-in at insanity 0.45 play no burst sound ({sound.Played(HudVoice.Burst)} plays), dip in each half second ({dipped[0]}, {dipped[1]}, {dipped[2]}) and match a model with no sound bit for bit ({identical}).");
        }
    }
}
