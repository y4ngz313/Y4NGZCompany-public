using System;
using System.Globalization;
using GameNetcodeStuff;
using UnityEngine;

namespace Y4NGZUI
{
    /// <summary>One clip for the audio to start: <see cref="Kind"/> (exhale or inhale) at <see cref="StartAt"/> on the audio clock (<see cref="HelmetBreath.Now"/>), at the episode's <see cref="Level"/> then.</summary>
    internal struct HelmetBreathCue
    {
        internal HelmetBreathEvent Kind;
        internal double StartAt;
        internal float Level;
    }

    /// <summary>
    /// The local player's helmet breath episode: the live side of <see cref="HelmetBreathModel"/>. It counts the stamina
    /// emptyings, owns the breath's phase for the whole episode and is read by the sound (<see cref="HelmetAudio"/>, which
    /// ticks it) and by the fog puff on the glass (<see cref="VisorFogStage"/>). The episode runs whether or not a sound
    /// plays: <c>Helmet Sound</c> and <c>Breath Volume</c> at 0 only silence it. Under water there is no breath: an episode
    /// ends on the way in and none starts. The state resets with <see cref="Reset"/> on death, loss of control, round end,
    /// disconnect and teardown. Client-local: every input is the local player's own state, so there is nothing to sync.
    /// <para>
    /// Sound and puff share one timeline on the audio clock (<see cref="Now"/>, <c>AudioSettings.dspTime</c> smoothed
    /// between its buffer-sized steps). The breath's phase clock crosses an exhale or an inhale; the crossing's time, plus
    /// <see cref="HelmetBreathModel.LeadSeconds"/>, is when the clip starts (<see cref="TakeCue"/>, played with
    /// <c>PlayScheduled</c>), and the puff is a function of the same times and of the clips' measured audible onsets and
    /// lengths (<see cref="PuffFront"/>), so it blooms at the audible start of the exhale and recedes through the inhale
    /// whether or not any sound plays.
    /// </para>
    /// </summary>
    internal static class HelmetBreath
    {
        private static HelmetBreathState _state;
        private static double _epiStart; // Now at the episode's start
        private static double _lastClock; // Now at the last tick, for the phase clock's step
        private static double _exhaleAt = double.NaN; // Now when the current breath's exhale clip starts; NaN before the first crossing
        private static double _inhaleAt = double.NaN; // Now when the current breath's inhale clip starts; NaN until its crossing
        private static bool _exhaleLogged;
        private static HelmetBreathCue _cue;
        private static bool _hasCue;
        private static double _lastDsp;
        private static double _lastDspReal;
        private static double _clock;
        private static double _bufferSeconds;

        /// <summary>An episode is running: the breath has started and not yet ended.</summary>
        internal static bool Active => _state.Playing;

        /// <summary>The episode's level 0..1: 1 while it runs at full, falling to 0 across its fade; 0 when none runs.</summary>
        internal static float Level => HelmetBreathModel.Level(_state);

        /// <summary>The breath's phase clock 0..1: exhale at 0, inhale at <see cref="HelmetBreathModel.InhaleAt"/>; 0 when none runs. It decides when the clips start; the puff follows the clips.</summary>
        internal static float Phase01 => _state.Phase01;

        /// <summary>
        /// The audio clock in seconds: <c>AudioSettings.dspTime</c>, which moves in buffer-sized steps, carried forward by
        /// real time between its steps (never more than one buffer past it) and never backwards.
        /// </summary>
        internal static double Now()
        {
            double dsp = AudioSettings.dspTime;
            double real = Time.realtimeSinceStartupAsDouble;
            if (dsp < _lastDsp)
                Rebase(dsp, real);

            if (dsp != _lastDsp)
            {
                _lastDsp = dsp;
                _lastDspReal = real;
            }

            if (!(_bufferSeconds > 0d))
            {
                AudioSettings.GetDSPBufferSize(out int length, out _);
                int rate = AudioSettings.outputSampleRate;
                _bufferSeconds = length > 0 && rate > 0 ? (double)length / rate : 0.02d;
            }

            double carried = dsp + Math.Min(real - _lastDspReal, _bufferSeconds);
            _clock = Math.Max(_clock, carried);
            return _clock;
        }

        /// <summary>
        /// <c>AudioSettings.dspTime</c> went backwards: the audio system restarted (a device or configuration change). The
        /// clock restarts at the new <paramref name="dsp"/> and every time of the running breath moves with it, so the
        /// episode carries on where it was; the buffer size is read again, and a clip queued on the old clock is dropped.
        /// </summary>
        private static void Rebase(double dsp, double real)
        {
            double shift = dsp - _clock;
            _clock = dsp;
            _lastDsp = dsp;
            _lastDspReal = real;
            _bufferSeconds = 0d;
            _epiStart += shift;
            _lastClock += shift;
            _exhaleAt += shift;
            _inhaleAt += shift;
            _hasCue = false;
        }

        /// <summary>Seconds from the episode's start to <paramref name="now"/> (<see cref="Now"/>).</summary>
        internal static float EpisodeSeconds(double now) => (float)(now - _epiStart);

        /// <summary>
        /// The puff's front 0..1 at <paramref name="now"/>: 0 with no episode or before the current exhale's audible onset,
        /// blooming over the exhale clip's audible length and receding through the inhale clip's
        /// (<see cref="HelmetBreathModel.PuffFront"/>). The puff's density is this times <see cref="Level"/>.
        /// </summary>
        internal static float PuffFront(double now)
        {
            if (!_state.Playing || double.IsNaN(_exhaleAt))
                return 0f;

            float sinceExhale = (float)(now - (_exhaleAt + HelmetBreathModel.ExhaleOnsetSeconds));
            float sinceInhale = double.IsNaN(_inhaleAt) ? -1f : (float)(now - (_inhaleAt + HelmetBreathModel.InhaleOnsetSeconds));
            return HelmetBreathModel.PuffFront(sinceExhale, sinceInhale);
        }

        /// <summary>The clip the audio should start next, once; false when there is none. A cue not taken before the next one is replaced.</summary>
        internal static bool TakeCue(out HelmetBreathCue cue)
        {
            cue = _cue;
            bool had = _hasCue;
            _hasCue = false;
            return had;
        }

        /// <summary>
        /// One tick for the alive, controlled <paramref name="local"/> player: the trigger and length, a pilot trigger, then
        /// the clock, which queues a cue at each crossing.
        /// </summary>
        internal static void Tick(PlayerControllerB local, bool underwater, float deltaTime)
        {
            double now = Now();
            HelmetBreathChange change = HelmetBreathModel.Exert(ref _state, local.isExhausted, local.sprintMeter, deltaTime);
            if (underwater)
            {
                if (_state.Playing)
                {
                    if (change != HelmetBreathChange.Started)
                        LogStop("underwater");
                    HelmetBreathModel.Stop(ref _state);
                }

                ClearBreath();
                return;
            }

            if (change == HelmetBreathChange.Started)
            {
                BeginBreath(now);
                VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                    "helmet breath start: stamina emptied twice {0:F1} s apart (at {1:F1} s and {2:F1} s since the helmet reset)",
                    _state.Clock - _state.FirstEmptyAt, _state.FirstEmptyAt, _state.Clock));
            }
            else if (change == HelmetBreathChange.Finished)
            {
                LogStop("finished");
                ClearBreath();
            }

            if (VisorPostFxSettings.TakeDebugBreath() && !_state.Playing)
            {
                HelmetBreathModel.Begin(ref _state);
                BeginBreath(now);
                VisorPostFxHost.Info("helmet breath start: pilot trigger");
            }

            float step = (float)Math.Min(Math.Max(now - _lastClock, 0d), HelmetBreathModel.MaxStepSeconds);
            _lastClock = now;
            float previous = _state.Phase01;
            HelmetBreathEvent crossed = HelmetBreathModel.Step(ref _state, step);
            if (crossed != HelmetBreathEvent.None)
                Schedule(crossed, now - step + step * HelmetBreathModel.CrossingFraction(previous, _state.Phase01, crossed), now);

            LogExhaleStart(now);
        }

        /// <summary>Ends the episode and forgets the emptyings counted, with a stop line naming <paramref name="reason"/> when one was running.</summary>
        internal static void Reset(string reason)
        {
            if (_state.Playing)
                LogStop(reason);
            _state = default;
            ClearBreath();
        }

        private static void BeginBreath(double now)
        {
            ClearBreath();
            _epiStart = now;
            _lastClock = now;
        }

        private static void ClearBreath()
        {
            _exhaleAt = double.NaN;
            _inhaleAt = double.NaN;
            _exhaleLogged = false;
            _hasCue = false;
        }

        /// <summary>
        /// Queues the clip for a crossing that happened at <paramref name="crossedAt"/>: it starts
        /// <see cref="HelmetBreathModel.LeadSeconds"/> later, never closer than <see cref="HelmetBreathModel.MinLeadSeconds"/>
        /// to <paramref name="now"/>. An exhale starts a new breath for the puff; an inhale joins the current one.
        /// </summary>
        private static void Schedule(HelmetBreathEvent kind, double crossedAt, double now)
        {
            double startAt = Math.Max(crossedAt + HelmetBreathModel.LeadSeconds, now + HelmetBreathModel.MinLeadSeconds);
            if (kind == HelmetBreathEvent.Exhale)
            {
                _exhaleAt = startAt;
                _inhaleAt = double.NaN;
                _exhaleLogged = false;
            }
            else
            {
                _inhaleAt = startAt;
            }

            _cue = new HelmetBreathCue { Kind = kind, StartAt = startAt, Level = Level };
            _hasCue = true;
        }

        // Under the Pilot, one line when the exhale's onset passes.
        private static void LogExhaleStart(double now)
        {
            if (!VisorPostFxHost.PilotLines || _exhaleLogged || double.IsNaN(_exhaleAt))
                return;

            double onset = _exhaleAt + HelmetBreathModel.ExhaleOnsetSeconds;
            if (now < onset)
                return;

            _exhaleLogged = true;
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                "helmet breath exhale start t={0:F3}", onset - _epiStart));
        }

        private static void LogStop(string reason) =>
            VisorPostFxHost.Info(string.Format(CultureInfo.InvariantCulture,
                "helmet breath stop ({0}) after {1:F1} s", reason, _state.Elapsed));
    }
}
