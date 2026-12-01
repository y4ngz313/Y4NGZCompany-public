using System;
using System.Collections.Generic;
using Y4NGZUI;
using Y4NGZUI.Themes.Immersive;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The typing tick of the Immersive moon card's print (<see cref="VisorTypingTicks"/> with the moon card's sound): one
    /// <see cref="HudSound.MoonCardType"/> per character that appears, at most one per 45 ms, none while the card is not heard, and
    /// the real card's print (<see cref="VisorMoonCardModel.Printed"/>) through the limiter as the renderer steps it. The contract
    /// card's rows are VisorTypingTickRows in the contract regression.
    /// </summary>
    internal static class VisorMoonTypingTickRows
    {
        private const float Advance = 0.8596f; // the frame font's advance per px of cap, as measured
        private const string Summary = "POPULATION: Abandoned\nCONDITIONS: Arid, thick haze\nFAUNA: Unknown";

        internal static void Run(Action<bool, string> assert)
        {
            EachCharacterTicksTheMoonSound(assert);
            MoonTicksAreSpacedByTheGap(assert);
            HiddenMoonCardNeverTicksLate(assert);
            DeadMoonPlayBreaksNothing(assert);
            PrintTimelineTicksOnlyWhileItPrints(assert);
        }

        private static void EachCharacterTicksTheMoonSound(Action<bool, string> assert)
        {
            var sound = new FakeOut();
            var ticks = new VisorTypingTicks(false);
            bool all = true;
            for (int count = 1; count <= 8; count++)
                all &= ticks.Step(sound, count * 0.1f, count, true, count * 0.13f);
            bool held = !ticks.Step(sound, 1f, 8, true) && !ticks.Step(sound, 1.5f, 8, true);
            bool moon = sound.Sounds.Count == 8 && sound.OnlyMoonOnTick;
            assert(all && held && moon,
                $"MT-1: each new character of the moon card ticks once, always HudSound.MoonCardType on the tick voice whatever the draw: 8 characters 100 ms apart played {sound.Sounds.Count} (every step true {all}); a count that stays plays nothing ({held}); moon sound on the tick voice only {sound.OnlyMoonOnTick}.");
        }

        private static void MoonTicksAreSpacedByTheGap(Action<bool, string> assert)
        {
            var close = new FakeOut();
            var closeTicks = new VisorTypingTicks(false);
            closeTicks.Step(close, 0f, 1, true);
            closeTicks.Step(close, 0.02f, 2, true);
            closeTicks.Step(close, 0.1f, 2, true);

            var apart = new FakeOut();
            var apartTicks = new VisorTypingTicks(false);
            apartTicks.Step(apart, 0f, 1, true);
            apartTicks.Step(apart, 0.05f, 2, true);
            assert(close.Sounds.Count == 1 && apart.Sounds.Count == 2,
                $"MT-2: the moon card's ticks keep the 45 ms limit: characters 20 ms apart tick once and the one inside the gap is not played later ({close.Sounds.Count}); 50 ms apart tick twice ({apart.Sounds.Count}).");
        }

        // Each term of the card being heard alone silences it, and characters printed meanwhile never tick later.
        private static void HiddenMoonCardNeverTicksLate(Action<bool, string> assert)
        {
            bool notDrawn = VisorTypingTicks.Heard(false, true, false);
            bool hudHidden = VisorTypingTicks.Heard(true, false, false);
            bool gone = VisorTypingTicks.Heard(true, true, true);
            var sound = new FakeOut();
            var ticks = new VisorTypingTicks(false);
            bool played = false;
            played |= ticks.Step(sound, 0.1f, 1, notDrawn);
            played |= ticks.Step(sound, 0.2f, 2, hudHidden);
            played |= ticks.Step(sound, 0.3f, 3, gone);
            bool late = ticks.Step(sound, 0.4f, 3, VisorTypingTicks.Heard(true, true, false));
            bool next = ticks.Step(sound, 0.5f, 4, VisorTypingTicks.Heard(true, true, false));
            assert(!notDrawn && !hudHidden && !gone && !played && !late && next && sound.Sounds.Count == 1,
                $"MT-3: a moon card that is not drawn ({notDrawn}), under a hidden HUD ({hudHidden}) or in a gone dropout ({gone}) plays nothing while its characters appear ({played}); heard again with the same count it ticks nothing late ({late}) and the next new character ticks ({next}).");
        }

        private static void DeadMoonPlayBreaksNothing(Action<bool, string> assert)
        {
            var sound = new FakeOut { Accept = false };
            var ticks = new VisorTypingTicks(false);
            bool failed = ticks.Step(sound, 0f, 1, true);
            bool failedAgain = ticks.Step(sound, 0.01f, 2, true);
            sound.Accept = true;
            bool recovered = ticks.Step(sound, 0.02f, 3, true);
            assert(!failed && !failedAgain && sound.Calls == 3 && recovered && sound.Sounds.Count == 1,
                $"MT-4: a Play that returns false plays nothing and breaks nothing ({failed}, {failedAgain}); it does not start the gap, so the next character ticks as soon as the sound plays ({recovered}).");
        }

        // The real card's print (87 characters with its security line) at 60 frames a second as the renderer steps it: it ticks while
        // the print runs, 1.5 to 4.4 s, and Follows once it has ended.
        private static void PrintTimelineTicksOnlyWhileItPrints(Action<bool, string> assert)
        {
            var model = new VisorMoonCardModel();
            model.SetAdvance(Advance);
            model.SetHeader("41 Experimentation");
            model.SetSummary(Summary);
            model.SetWeather("Stormy");
            model.SetRisk("B");
            model.SetSecurity("FACILITY SECURITY: ACTIVE");

            var sound = new FakeOut();
            var ticks = new VisorTypingTicks(false);
            int previous = 0;
            int inside = 0;
            int outside = 0;
            bool onGrowth = true;
            bool spaced = true;
            float last = float.NegativeInfinity;
            for (int frame = 0; frame <= 360; frame++)
            {
                float t = frame / 60f;
                int printed = model.Printed(t);
                int before = sound.Sounds.Count;
                if (t < model.PrintEnd)
                    ticks.Step(sound, t, printed, true);
                else
                    ticks.Follow(printed);
                if (sound.Sounds.Count > before)
                {
                    onGrowth &= printed > previous;
                    spaced &= t - last >= VisorTypingTicks.MinGapSeconds - 1e-4f;
                    last = t;
                    if (t >= 1.5f && t <= model.PrintEnd)
                        inside++;
                    else
                        outside++;
                }

                previous = printed;
            }

            assert(Math.Abs(model.PrintEnd - 4.4f) < 1e-4f && inside >= 40 && inside <= 66 && outside == 0 && onGrowth && spaced && sound.Sounds.Count == inside && sound.OnlyMoonOnTick,
                $"MT-5: the real card's print through the limiter ticks only from 1.5 to 4.4 s, one per 45 ms at most and only on a frame where the count grew: {inside} ticks inside, {outside} before the print and after it (growth {onGrowth}, spacing {spaced}, print end {model.PrintEnd}).");
        }

        // The sound out as a row sees it: what PlayOneShot was asked for, accepted or not.
        private sealed class FakeOut : IHudSoundOut
        {
            internal readonly List<HudSound> Sounds = new List<HudSound>();
            internal bool Accept = true;
            internal int Calls;
            private bool _wrong;

            internal bool OnlyMoonOnTick => !_wrong;

            public bool Play(HudVoice voice, HudSound sound, bool loop) => false;

            public bool PlayOneShot(HudVoice voice, HudSound sound)
            {
                Calls++;
                _wrong |= voice != HudVoice.Tick || sound != HudSound.MoonCardType;
                if (!Accept)
                    return false;
                Sounds.Add(sound);
                return true;
            }

            public void SetGain(HudVoice voice, float gain)
            {
            }

            public void Stop(HudVoice voice)
            {
            }

            public bool TryHeard(HudVoice voice, out int samples, out int length)
            {
                samples = length = 0;
                return false;
            }
        }
    }
}
