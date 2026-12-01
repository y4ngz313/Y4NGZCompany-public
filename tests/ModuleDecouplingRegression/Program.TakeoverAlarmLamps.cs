// The ship's four red alarm lamps during a takeover: the pulse taken from the game's ShipAlarm clip,
// and what each LateUpdate writes from the takeover's alarm, a destroyed lamp, the ship animator's own
// AlarmRinging and the manager's end. The rows run the shipped TakeoverAlarmLampPolicy and state.

using System;
using Y4NGZCompany.Core;
using static TestRun;

namespace ModuleDecouplingRegression
{
    internal static partial class Program
    {
        // The game's ShipAlarm clip, in lumen: one peak for every lamp, and each lamp's own low
        // (Light, Light (1), Light (2), Light (3)).
        private const float AlarmLampClipPeak = 915.8348f;
        private static readonly float[] AlarmLampClipLows = { 171.6023f, 128.62402f, 123.251724f, 246.81439f };

        // The scene's RedLight Light.intensity, in candela, for that peak.
        private const float AlarmLampScenePeakCandela = 72.879814f;
        private const float AlarmLampTolerance = 1e-3f;

        private static void TakeoverAlarmLampRows()
        {
            AlarmLampPulseFollowsTheGameClip();
            AlarmLampsAreLitExactlyWhileTheAlarmPlays();
            AlarmLampsEndWithoutAWriteUnderTheGamesOwnAlarm();
            AlarmLampsDropWithoutAWriteWhenALampIsDestroyed();
            AlarmLampsEndWhenTheManagerIsDestroyed();
            MissingAlarmLampsLightNone();
            SecondTakeoverKeepsTheLampsLitAndRestartsThePulse();
        }

        private static bool AlarmLampNear(float expected, float actual) =>
            Math.Abs(expected - actual) <= AlarmLampTolerance;

        private static void AlarmLampPulseFollowsTheGameClip()
        {
            float half = TakeoverAlarmLampPolicy.HalfPeriodSeconds;
            float period = TakeoverAlarmLampPolicy.PeriodSeconds;
            for (int lamp = 0; lamp < TakeoverAlarmLampPolicy.LampCount; lamp++)
            {
                float low = AlarmLampClipLows[lamp];
                Assert(AlarmLampNear(AlarmLampClipPeak, TakeoverAlarmLampPolicy.Lumens(lamp, 0f)),
                    $"Alarm lamp {lamp} must start its pulse at the clip's peak {AlarmLampClipPeak} lm.");
                Assert(AlarmLampNear(low, TakeoverAlarmLampPolicy.Lumens(lamp, half)),
                    $"Alarm lamp {lamp} must reach its own low {low} lm half a period ({half} s) in.");
                Assert(AlarmLampNear(AlarmLampClipPeak, TakeoverAlarmLampPolicy.Lumens(lamp, period)),
                    $"Alarm lamp {lamp} must be back at the peak one period ({period} s) in.");

                bool inRange = true;
                for (int step = 0; step <= 300; step++)
                {
                    float lumens = TakeoverAlarmLampPolicy.Lumens(lamp, 3f * period * step / 300f);
                    inRange &= lumens >= low - AlarmLampTolerance && lumens <= AlarmLampClipPeak + AlarmLampTolerance;
                }
                Assert(inRange, $"Alarm lamp {lamp} must stay within [{low}, {AlarmLampClipPeak}] lm over three periods.");

                float peakCandela = TakeoverAlarmLampPolicy.Lumens(lamp, 0f) * TakeoverAlarmLampPolicy.LumensToCandela;
                Assert(AlarmLampNear((float)(AlarmLampClipPeak / (4.0 * Math.PI)), peakCandela)
                       && AlarmLampNear(AlarmLampScenePeakCandela, peakCandela),
                    $"Alarm lamp {lamp}'s peak must be written as {AlarmLampScenePeakCandela} cd (lumen / 4π), not {peakCandela}.");
            }
        }

        private static void AlarmLampsAreLitExactlyWhileTheAlarmPlays()
        {
            var state = new TakeoverAlarmLampState();
            Assert(state.Frame(alarmPlaying: true, lampDestroyed: false, gameAlarmRinging: false, managerDestroyed: false)
                   == TakeoverAlarmLampAction.None,
                "Before any lookup the alarm must light no lamp.");

            state.Lookup(TakeoverAlarmLampPolicy.LampCount, 10f);
            Assert(state.Frame(false, false, false, false) == TakeoverAlarmLampAction.None && !state.Lit,
                "Found lamps must stay dark until the alarm plays.");
            Assert(state.Frame(true, false, false, false) == TakeoverAlarmLampAction.Light
                   && state.Frame(true, false, true, false) == TakeoverAlarmLampAction.Light && state.Lit,
                "Four found lamps must be lit every frame the alarm plays, whatever AlarmRinging says.");
            Assert(state.Frame(false, false, false, false) == TakeoverAlarmLampAction.EndWithWriteBack && !state.Lit,
                "The first frame the alarm no longer plays must end the lamps with the write-back.");
            Assert(state.Frame(false, false, false, false) == TakeoverAlarmLampAction.None,
                "Ended lamps must not be written again.");
        }

        private static void AlarmLampsEndWithoutAWriteUnderTheGamesOwnAlarm()
        {
            var state = new TakeoverAlarmLampState();
            state.Lookup(TakeoverAlarmLampPolicy.LampCount, 0f);
            state.Frame(true, false, false, false);
            Assert(state.Frame(false, false, true, false) == TakeoverAlarmLampAction.EndWithoutWrite && !state.Lit,
                "With AlarmRinging on, the end must write nothing, so the animator keeps the lamps lit.");
            Assert(state.Frame(false, false, true, false) == TakeoverAlarmLampAction.None,
                "After that end nothing more may be written while AlarmRinging stays on.");
        }

        private static void AlarmLampsDropWithoutAWriteWhenALampIsDestroyed()
        {
            var state = new TakeoverAlarmLampState();
            state.Lookup(TakeoverAlarmLampPolicy.LampCount, 0f);
            state.Frame(true, false, false, false);
            Assert(state.Frame(true, true, false, false) == TakeoverAlarmLampAction.Drop && !state.HasLamps && !state.Lit,
                "A destroyed lamp or ship must drop the cache without a write.");
            Assert(state.Frame(true, false, false, false) == TakeoverAlarmLampAction.None,
                "A dropped cache must light nothing until the next lookup.");
        }

        private static void AlarmLampsEndWhenTheManagerIsDestroyed()
        {
            var state = new TakeoverAlarmLampState();
            state.Lookup(TakeoverAlarmLampPolicy.LampCount, 0f);
            Assert(state.Frame(false, false, false, managerDestroyed: true) == TakeoverAlarmLampAction.None,
                "Ending lamps that are not lit must write nothing.");

            state.Frame(true, false, false, false);
            Assert(state.Frame(true, false, false, managerDestroyed: true) == TakeoverAlarmLampAction.EndWithWriteBack
                   && !state.Lit,
                "A manager destroyed while the lamps are lit must end them with the write-back.");

            state.Frame(true, false, false, false);
            Assert(state.Frame(true, false, true, managerDestroyed: true) == TakeoverAlarmLampAction.EndWithoutWrite,
                "A manager destroyed under the game's own AlarmRinging must end the lamps without a write.");
        }

        private static void MissingAlarmLampsLightNone()
        {
            var state = new TakeoverAlarmLampState();
            state.Lookup(TakeoverAlarmLampPolicy.LampCount - 1, 0f);
            Assert(state.Frame(true, false, false, false) == TakeoverAlarmLampAction.None && !state.Lit,
                "Fewer than four lamps found must light none while the alarm plays.");
        }

        private static void SecondTakeoverKeepsTheLampsLitAndRestartsThePulse()
        {
            var state = new TakeoverAlarmLampState();
            state.Lookup(TakeoverAlarmLampPolicy.LampCount, 1f);
            state.Frame(true, false, false, false);

            state.Lookup(TakeoverAlarmLampPolicy.LampCount, 5.2f);
            Assert(state.Lit && state.PulseStartSeconds == 5.2f,
                "A second takeover's lookup that finds the lamps again must keep them lit and restart the pulse.");
            Assert(state.Frame(true, false, false, false) == TakeoverAlarmLampAction.Light,
                "The lamps must stay lit through a second takeover's lookup.");
            Assert(AlarmLampNear(AlarmLampClipPeak, TakeoverAlarmLampPolicy.Lumens(0, 5.2f - state.PulseStartSeconds)),
                "The restarted pulse must begin at the peak.");

            state.Lookup(TakeoverAlarmLampPolicy.LampCount - 1, 6f);
            Assert(!state.Lit && state.Frame(true, false, false, false) == TakeoverAlarmLampAction.None,
                "A second lookup that misses a lamp must light none.");
        }
    }
}
