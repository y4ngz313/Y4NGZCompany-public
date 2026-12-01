using System;
using Y4NGZUI;

namespace GlobalUiToggleRegression
{
    /// <summary>
    /// The helmet breath (<see cref="HelmetBreathModel"/>): it plays only after the stamina has run out twice within
    /// 30 seconds, stops by itself within its cap, and a reset (death, revive, round end, disconnect) forgets what was
    /// counted. Steps the production model every quarter second, which float adds exactly, with the inputs vanilla's
    /// <c>PlayerControllerB</c> gives: <c>isExhausted</c> turns true on a meter under 0.1, back to false over 0.2, and a
    /// sprint starts only from 0.3.
    /// </summary>
    internal static class HelmetBreathRows
    {
        private const float Tick = 0.25f;
        private const float EmptyMeter = 0.05f; // the meter as vanilla marks the player exhausted
        private const float RestedMeter = 1f;
        private const float TiredMeter = 0.25f; // exhaustion cleared (over 0.2), no sprint yet (under 0.3)

        internal static void Run(Action<bool, string> assert)
        {
            TwoEmptyingsWithinTheWindowStartIt(assert);
            VanillasReMarkOnATiredMeterIsNotASecondEmptying(assert);
            ItStopsByItself(assert);
            AResetForgetsTheCount(assert);
            ThePuffFollowsTheAudibleClips(assert);
        }

        // ---------------------------------------------------------------- HB-WINDOW

        private static void TwoEmptyingsWithinTheWindowStartIt(Action<bool, string> assert)
        {
            var state = default(HelmetBreathState);
            HelmetBreathChange first = Empty(ref state);
            float firstAt = state.Clock;
            HelmetBreathChange between = Hold(ref state, 29f - Tick, false, RestedMeter, out _);
            HelmetBreathChange second = Empty(ref state);
            assert(first == HelmetBreathChange.None && between == HelmetBreathChange.None && second == HelmetBreathChange.Started
                    && state.Clock - firstAt == 29f && state.FirstEmptyAt == firstAt && HelmetBreathModel.Level(state) == 1f,
                $"HB-WINDOW: stamina emptied at t=0 and t=29 must start the breath at the second emptying (first {first}, between {between}, second {second}, gap {state.Clock - firstAt}).");

            state = default;
            Empty(ref state);
            Hold(ref state, 31f - Tick, false, RestedMeter, out _);
            HelmetBreathChange late = Empty(ref state);
            float lateAt = state.Clock;
            assert(late == HelmetBreathChange.None && !state.Playing && state.Waiting && state.FirstEmptyAt == lateAt,
                $"HB-WINDOW: stamina emptied at t=0 and t=31 must not start the breath; the second emptying waits as the first of a new pair (got {late}).");

            Hold(ref state, 10f - Tick, false, RestedMeter, out _);
            HelmetBreathChange third = Empty(ref state);
            assert(third == HelmetBreathChange.Started,
                $"HB-WINDOW: a third emptying 10 s after the late one must start the breath: any two within 30 s count (got {third}).");
        }

        // ---------------------------------------------------------------- HB-REARM

        private static void VanillasReMarkOnATiredMeterIsNotASecondEmptying(Action<bool, string> assert)
        {
            // Holding sprint after running out: vanilla clears isExhausted over 0.2 and marks it again while the meter
            // is under 0.3, without a sprint in between.
            var state = default(HelmetBreathState);
            Empty(ref state);
            HelmetBreathChange flicker = HelmetBreathChange.None;
            for (int i = 0; i < 5; i++)
            {
                Hold(ref state, 1f, false, TiredMeter, out _);
                HelmetBreathChange change = HelmetBreathModel.Exert(ref state, true, TiredMeter, Tick);
                if (change != HelmetBreathChange.None)
                    flicker = change;
            }
            assert(flicker == HelmetBreathChange.None && !state.Playing,
                $"HB-REARM: vanilla re-marking a tired player (meter under 0.3) as exhausted must not count as a second emptying (got {flicker}).");

            Hold(ref state, 1f, false, RestedMeter, out _);
            HelmetBreathChange real = Empty(ref state);
            assert(real == HelmetBreathChange.Started,
                $"HB-REARM: once the meter is back at 0.3 a real second emptying within 30 s must start the breath (got {real}).");
        }

        // ---------------------------------------------------------------- HB-LENGTH

        private static void ItStopsByItself(Action<bool, string> assert)
        {
            // Recovered: full strength, then a fade, silent RecoverySeconds after the start.
            HelmetBreathState state = Started();
            float startAt = state.Clock;
            int inhales = 0;
            int exhales = 0;
            float finishedAt = float.NaN;
            bool fullBeforeFade = true;
            bool fadedBetween = false;
            for (int i = 0; i < (int)(60f / Tick); i++)
            {
                HelmetBreathChange change = HelmetBreathModel.Exert(ref state, false, RestedMeter, Tick);
                float elapsed = state.Clock - startAt;
                float level = HelmetBreathModel.Level(state);
                if (elapsed < HelmetBreathModel.RecoverySeconds - HelmetBreathModel.FadeSeconds && level != 1f)
                    fullBeforeFade = false;
                if (level > 0f && level < 1f)
                    fadedBetween = true;
                if (change == HelmetBreathChange.Finished && float.IsNaN(finishedAt))
                    finishedAt = elapsed;

                HelmetBreathEvent sound = HelmetBreathModel.Step(ref state, Tick);
                bool after = !float.IsNaN(finishedAt);
                if (sound == HelmetBreathEvent.Inhale)
                    inhales += after ? 1000 : 1;
                else if (sound == HelmetBreathEvent.Exhale)
                    exhales += after ? 1000 : 1;
            }
            assert(finishedAt == HelmetBreathModel.RecoverySeconds && fullBeforeFade && fadedBetween
                    && inhales > 0 && inhales < 1000 && exhales > 0 && exhales < 1000 && !state.Playing,
                $"HB-LENGTH: with the meter recovered the breath must breathe at full level, fade, and stop by itself {HelmetBreathModel.RecoverySeconds} s after it starts, "
                + $"with no breath after that (stopped at {finishedAt} s, inhales {inhales}, exhales {exhales}).");

            // Still winded: the fade waits for the meter, but never past the cap.
            state = Started();
            startAt = state.Clock;
            HelmetBreathChange winded = Hold(ref state, 60f, false, TiredMeter, out float windedAt);
            assert(winded == HelmetBreathChange.Finished && windedAt - startAt == HelmetBreathModel.MaxSeconds,
                $"HB-LENGTH: a meter that stays low must hold the breath longer, and stop it at the {HelmetBreathModel.MaxSeconds} s cap (stopped at {windedAt - startAt} s).");

            // Emptying again and again while it plays extends it, never past the cap; once it has stopped, only a new
            // pair of emptyings starts it again.
            state = Started();
            startAt = state.Clock;
            float extendedAt = float.NaN;
            int starts = 0;
            int emptiesSinceStop = -1; // -1 while a breath plays
            bool everyStartFromAPair = true;
            for (int i = 0; i < 30; i++)
            {
                if (Hold(ref state, 1f, false, RestedMeter, out float at) == HelmetBreathChange.Finished)
                {
                    emptiesSinceStop = 0;
                    if (float.IsNaN(extendedAt))
                        extendedAt = at - startAt;
                }

                HelmetBreathChange change = Empty(ref state);
                if (change == HelmetBreathChange.Finished)
                {
                    // The emptying landed while it played: an extension, not the first of a new pair.
                    emptiesSinceStop = 0;
                    if (float.IsNaN(extendedAt))
                        extendedAt = state.Clock - startAt;
                }
                else if (emptiesSinceStop >= 0)
                {
                    emptiesSinceStop++;
                }
                if (change == HelmetBreathChange.Started)
                {
                    starts++;
                    everyStartFromAPair &= emptiesSinceStop >= 2;
                    emptiesSinceStop = -1;
                }
            }
            assert(extendedAt > HelmetBreathModel.RecoverySeconds && extendedAt <= HelmetBreathModel.MaxSeconds,
                $"HB-LENGTH: emptying every 1.25 s while it plays must extend the breath, but it must stop by the {HelmetBreathModel.MaxSeconds} s cap (stopped at {extendedAt} s).");
            assert(starts >= 1 && everyStartFromAPair,
                $"HB-LENGTH: after it stops the breath must start again only from a new pair of emptyings (starts {starts}, every start from a pair {everyStartFromAPair}).");

            state = Started();
            Hold(ref state, 20f, false, RestedMeter, out _);
            HelmetBreathChange held = Hold(ref state, 60f, true, EmptyMeter, out _);
            assert(held == HelmetBreathChange.None && !state.Playing,
                $"HB-LENGTH: staying exhausted after the breath has stopped must not start it again (got {held}).");
        }

        // ---------------------------------------------------------------- HB-RESET

        private static void AResetForgetsTheCount(Action<bool, string> assert)
        {
            var state = default(HelmetBreathState);
            Empty(ref state);
            state = default;
            Hold(ref state, 5f, false, RestedMeter, out _);
            HelmetBreathChange afterReset = Empty(ref state);
            assert(afterReset == HelmetBreathChange.None && !state.Playing && state.Waiting,
                $"HB-RESET: an emptying before a reset (death, round end) and one after it must not start the breath (got {afterReset}).");

            state = Started();
            state = default;
            HelmetBreathEvent sound = HelmetBreathModel.Step(ref state, Tick);
            assert(HelmetBreathModel.Level(state) == 0f && sound == HelmetBreathEvent.None,
                "HB-RESET: a reset while the breath plays must silence it at once.");
        }

        // ---------------------------------------------------------------- HB-PUFF

        private static void ThePuffFollowsTheAudibleClips(Action<bool, string> assert)
        {
            float beforeOnset = HelmetBreathModel.PuffFront(0f, -1f);
            float justAfter = HelmetBreathModel.PuffFront(0.001f, -1f);
            float full = HelmetBreathModel.PuffFront(HelmetBreathModel.ExhaleAudibleSeconds, -1f);
            float held = HelmetBreathModel.PuffFront(HelmetBreathModel.ExhaleAudibleSeconds + 0.3f, -1f);
            float receding = HelmetBreathModel.PuffFront(1f, HelmetBreathModel.InhaleAudibleSeconds / 2f);
            float gone = HelmetBreathModel.PuffFront(2f, HelmetBreathModel.InhaleAudibleSeconds);
            assert(beforeOnset == 0f && justAfter > 0f && full == HelmetBreathModel.PuffReach && held == full
                    && receding > 0f && receding < full && gone == 0f && HelmetBreathModel.PuffFront(float.NaN, 0f) == 0f,
                $"HB-PUFF: the puff must be 0 until the exhale clip's audible onset, grow from the first moment after it, be full by the end of its audible length, hold, recede through the inhale clip and be 0 at its end (got {beforeOnset}, {justAfter}, {full}, {held}, {receding}, {gone}).");

            var state = default(HelmetBreathState);
            HelmetBreathModel.Begin(ref state);
            float previous = state.Phase01;
            HelmetBreathEvent crossed = HelmetBreathModel.Step(ref state, 0.05f);
            float exhaleAt = HelmetBreathModel.CrossingFraction(previous, state.Phase01, crossed);
            float expected = (1f - previous) / (1f - previous + state.Phase01);
            previous = HelmetBreathModel.InhaleAt - 0.01f;
            state.Phase01 = HelmetBreathModel.InhaleAt + 0.03f;
            float inhaleAt = HelmetBreathModel.CrossingFraction(previous, state.Phase01, HelmetBreathEvent.Inhale);
            assert(crossed == HelmetBreathEvent.Exhale && Math.Abs(exhaleAt - expected) < 1e-4f && Math.Abs(inhaleAt - 0.25f) < 1e-4f
                    && HelmetBreathModel.CrossingFraction(0.2f, 0.3f, HelmetBreathEvent.None) == 1f,
                $"HB-PUFF: the crossing's place in a step must be the share of the step up to the wrap or to the inhale (exhale {exhaleAt} vs {expected}, inhale {inhaleAt} vs 0.25).");
        }

        /// <summary>A state whose breath has just started: two emptyings 10 s apart.</summary>
        private static HelmetBreathState Started()
        {
            var state = default(HelmetBreathState);
            Empty(ref state);
            Hold(ref state, 10f, false, RestedMeter, out _);
            Empty(ref state);
            return state;
        }

        /// <summary>One emptying: a tick with the player exhausted on an empty meter.</summary>
        private static HelmetBreathChange Empty(ref HelmetBreathState state) =>
            HelmetBreathModel.Exert(ref state, true, EmptyMeter, Tick);

        /// <summary>
        /// Steps <paramref name="seconds"/> with the same inputs and returns the first change reported (None when none),
        /// with the clock at it in <paramref name="at"/> (NaN when none).
        /// </summary>
        private static HelmetBreathChange Hold(ref HelmetBreathState state, float seconds, bool exhausted, float meter, out float at)
        {
            at = float.NaN;
            HelmetBreathChange first = HelmetBreathChange.None;
            int ticks = (int)Math.Round(seconds / Tick);
            for (int i = 0; i < ticks; i++)
            {
                HelmetBreathChange change = HelmetBreathModel.Exert(ref state, exhausted, meter, Tick);
                if (first == HelmetBreathChange.None && change != HelmetBreathChange.None)
                {
                    first = change;
                    at = state.Clock;
                }
            }
            return first;
        }
    }
}
