using System;

namespace Y4NGZUI
{
    /// <summary>What the breath clock crossed in one <see cref="HelmetBreathModel.Step"/>.</summary>
    internal enum HelmetBreathEvent
    {
        None,
        Exhale,
        Inhale,
    }

    /// <summary>What one <see cref="HelmetBreathModel.Exert"/> did to the breath.</summary>
    internal enum HelmetBreathChange
    {
        None,
        Started,
        Finished,
    }

    /// <summary>The breath between ticks. <c>default</c> is the state after a reset: nothing counted, silent, the clock at 0.</summary>
    internal struct HelmetBreathState
    {
        internal float Clock; // seconds since the last reset
        internal bool WasExhausted; // vanilla's isExhausted at the last step
        internal bool Spent; // an emptying was counted and the sprint meter has not left the winded range since
        internal bool Waiting; // one emptying is counted, at FirstEmptyAt, and waits for a second
        internal float FirstEmptyAt; // Clock at the counted emptying; at a start, the first of the pair
        internal bool Playing;
        internal float Elapsed; // seconds since the breath started; after it ends, the length it played
        internal float FadeAt; // Elapsed where the fade begins
        internal bool Fading;
        internal float Phase01; // the breath's own clock 0..1 while it plays, 0 otherwise: the exhale sounds and the puff blooms as it wraps past 0, the inhale at InhaleAt
    }

    /// <summary>
    /// The helmet breath as plain float maths, engine-free. It sounds only once the local player has emptied their
    /// stamina twice within <see cref="WindowSeconds"/>: an emptying is the moment vanilla marks the player exhausted
    /// (<c>PlayerControllerB.isExhausted</c> turning true), counted only when the sprint meter has been back at
    /// <see cref="VisorFogModel.WindedSprintMeter"/> (0.3, where vanilla lets a sprint start) since the last counted one.
    /// The breath then plays for <see cref="RecoverySeconds"/> and fades out over its last <see cref="FadeSeconds"/>; the
    /// fade waits while the meter is still under 0.3, and a further emptying restarts the recovery, both never past
    /// <see cref="MaxSeconds"/> from the start. <see cref="HelmetBreath"/> feeds it the player's state; the breath owns its
    /// clock for the whole episode, which drives both the sound (<see cref="Step"/>) and the fog puff on the glass
    /// (<see cref="PuffFront"/>, <see cref="PuffWeight"/>, <see cref="PuffRect"/>).
    /// </summary>
    internal static class HelmetBreathModel
    {
        // Trigger
        internal const float WindowSeconds = 30f; // two emptyings this close start the breath

        // Length
        internal const float RecoverySeconds = 8f; // start (or last emptying) to silence, fade included, once the meter has recovered
        internal const float FadeSeconds = 3f; // the last part of the breath, where its level falls from 1 to 0
        internal const float MaxSeconds = 12f; // hard cap from the start to silence, fade included

        // Cycle
        internal const float FastPeriodSeconds = 1.6f; // seconds per breath at level 1
        internal const float SlowPeriodSeconds = 3.2f; // seconds per breath at level 0, where the fade ends
        internal const float InhaleAt = 0.55f; // breath phase where the inhale sounds and the puff starts to recede
        internal const float OpenPhase01 = 0.999f; // phase a breath starts at: the first step wraps past 0, so it opens on an exhale

        // Clips and their schedule (helmet-breath-exhale-1.ogg, helmet-breath-inhale-1.ogg). The four timings were measured
        // on the shipped OGGs decoded to 44.1 kHz mono: the audible part runs from the first sample to the last sample whose
        // magnitude is over -40 dB of the clip's own peak (1 % of peak); see docs/assets/helmet-breath-audio.md.
        internal const float ExhaleOnsetSeconds = 0.006f; // exhale clip start to its audible onset
        internal const float ExhaleAudibleSeconds = 0.845f; // exhale clip audible length (onset to last sample over -40 dB)
        internal const float InhaleOnsetSeconds = 0.002f; // inhale clip start to its audible onset
        internal const float InhaleAudibleSeconds = 0.517f; // inhale clip audible length
        internal const float LeadSeconds = 0.1f; // a clip starts this long after its clock crossing, so it is queued on the audio clock before it plays; under 0.2 s, so the last breath's puff has receded (inhale audible end 1.4 s at the fastest rhythm) before the next crossing
        internal const float MinLeadSeconds = 0.03f; // a clip is never scheduled closer than this to the audio clock (a frame that ran long)
        internal const float MaxStepSeconds = 0.25f; // longest clock step the breath clock takes in one tick

        // Sound
        internal const float VolumeExponent = 0.7f; // volume = level^0.7 * VolumeGain: the fading breaths still carry
        internal const float VolumeGain = 0.45f;

        // Puff on the glass (the fog composite's breath patch, helmet UV)
        internal const float PuffReach = 1f; // furthest breath order the front reaches: order 1 never fogs
        internal const float PuffStrength = 1f; // puff density where it is full, at level 1
        internal const float PuffRectCentreU = 0.5f; // puff centre across, helmet UV
        internal const float PuffRectCentreV = 0.18f; // puff centre up, helmet UV: the lower part sits under the chin piece, so the puff comes out from behind it
        internal const float PuffRectWidth = 0.75f; // puff width, frame heights
        internal const float PuffRectHeight = 0.34f; // puff height, frame heights

        private const float LastFadeAt = MaxSeconds - FadeSeconds;

        /// <summary>
        /// One tick of the trigger and the breath's length. Counts a rising edge of <paramref name="exhausted"/> as an
        /// emptying unless the meter has stayed under <see cref="VisorFogModel.WindedSprintMeter"/> since the last counted
        /// one (vanilla re-marks a player who presses sprint on a meter under it). The second counted emptying within
        /// <see cref="WindowSeconds"/> of the first starts the breath and uses up the pair; one while it plays restarts
        /// the recovery. A NaN meter reads as low; a non-positive or NaN step moves no time.
        /// </summary>
        internal static HelmetBreathChange Exert(ref HelmetBreathState state, bool exhausted, float sprintMeter, float deltaTime)
        {
            float step = VisorFogModel.IsPositiveFinite(deltaTime) ? deltaTime : 0f;
            bool ready = sprintMeter >= VisorFogModel.WindedSprintMeter;
            state.Clock += step;
            if (ready)
                state.Spent = false;

            bool emptied = exhausted && !state.WasExhausted && !state.Spent;
            state.WasExhausted = exhausted;
            if (emptied)
                state.Spent = true;

            if (state.Playing)
            {
                state.Elapsed += step;
                if (emptied)
                {
                    state.Fading = false;
                    state.FadeAt = Math.Min(state.Elapsed + RecoverySeconds - FadeSeconds, LastFadeAt);
                }

                if (!state.Fading && state.Elapsed >= state.FadeAt)
                {
                    if (ready || state.FadeAt >= LastFadeAt)
                        state.Fading = true;
                    else
                        state.FadeAt = Math.Min(state.Elapsed, LastFadeAt);
                }

                if (!state.Fading || state.Elapsed < state.FadeAt + FadeSeconds)
                    return HelmetBreathChange.None;

                Stop(ref state);
                return HelmetBreathChange.Finished;
            }

            if (!emptied)
                return HelmetBreathChange.None;

            if (state.Waiting && state.Clock - state.FirstEmptyAt <= WindowSeconds)
            {
                state.Waiting = false;
                Begin(ref state);
                return HelmetBreathChange.Started;
            }

            state.Waiting = true;
            state.FirstEmptyAt = state.Clock;
            return HelmetBreathChange.None;
        }

        /// <summary>Starts a breath now: full level, the fade <see cref="RecoverySeconds"/> minus <see cref="FadeSeconds"/> away, the clock at <see cref="OpenPhase01"/>.</summary>
        internal static void Begin(ref HelmetBreathState state)
        {
            state.Playing = true;
            state.Elapsed = 0f;
            state.FadeAt = RecoverySeconds - FadeSeconds;
            state.Fading = false;
            state.Phase01 = OpenPhase01;
        }

        /// <summary>Ends a playing breath at once and rests the clock at 0; the emptyings already counted stay counted and <c>Elapsed</c> keeps the length it played.</summary>
        internal static void Stop(ref HelmetBreathState state)
        {
            state.Playing = false;
            state.Fading = false;
            state.Phase01 = 0f;
        }

        /// <summary>The breath's level 0..1: 1 while it plays, falling to 0 across the fade, 0 when silent.</summary>
        internal static float Level(in HelmetBreathState state)
        {
            if (!state.Playing)
                return 0f;
            return state.Fading ? VisorFogModel.Clamp01(1f - (state.Elapsed - state.FadeAt) / FadeSeconds) : 1f;
        }

        /// <summary>
        /// Seconds per breath: <see cref="SlowPeriodSeconds"/> at level 0, <see cref="FastPeriodSeconds"/> at level 1, so the
        /// breaths slow down as the episode fades.
        /// </summary>
        internal static float Period(float level) =>
            SlowPeriodSeconds + (FastPeriodSeconds - SlowPeriodSeconds) * VisorFogModel.Clamp01(level);

        /// <summary>The clock advanced by <paramref name="deltaTime"/> over <see cref="Period"/>, wrapped into [0, 1); NaN or infinite reads as 0.</summary>
        internal static float StepPhase(float phase01, float level, float deltaTime)
        {
            if (!VisorFogModel.IsFinite(phase01))
                return 0f;
            if (VisorFogModel.IsPositiveFinite(deltaTime))
                phase01 += deltaTime / Period(level);

            float wrapped = phase01 - (float)Math.Floor(phase01);
            return wrapped >= 1f || wrapped < 0f ? 0f : wrapped;
        }

        /// <summary>What the clock crossed from <paramref name="previous01"/> to <paramref name="phase01"/>: a wrap past 0 is an exhale, reaching <see cref="InhaleAt"/> an inhale.</summary>
        internal static HelmetBreathEvent Crossing(float previous01, float phase01)
        {
            if (phase01 < previous01)
                return HelmetBreathEvent.Exhale;
            if (previous01 < InhaleAt && phase01 >= InhaleAt)
                return HelmetBreathEvent.Inhale;
            return HelmetBreathEvent.None;
        }

        /// <summary>
        /// Where in the step from <paramref name="previous01"/> to <paramref name="phase01"/> the clock crossed
        /// <paramref name="crossed"/>, 0 at the start of the step and 1 at its end; 1 for no crossing or a step that did not move.
        /// </summary>
        internal static float CrossingFraction(float previous01, float phase01, HelmetBreathEvent crossed)
        {
            float advance;
            float toEvent;
            if (crossed == HelmetBreathEvent.Exhale)
            {
                toEvent = 1f - previous01;
                advance = toEvent + phase01;
            }
            else if (crossed == HelmetBreathEvent.Inhale)
            {
                toEvent = InhaleAt - previous01;
                advance = phase01 - previous01;
            }
            else
            {
                return 1f;
            }

            return advance > 0f ? VisorFogModel.Clamp01(toEvent / advance) : 1f;
        }

        /// <summary>
        /// One tick of the episode's own clock, after <see cref="Exert"/>: the phase advances at <see cref="Period"/> of the
        /// <see cref="Level"/> while the breath plays and rests at 0 otherwise. Returns what the clock crossed; a breath
        /// opens on an exhale (<see cref="OpenPhase01"/>) and the first inhale follows at <see cref="InhaleAt"/>.
        /// </summary>
        internal static HelmetBreathEvent Step(ref HelmetBreathState state, float deltaTime)
        {
            float level = Level(state);
            float previous = state.Phase01;
            if (!(level > 0f))
            {
                state.Phase01 = 0f;
                return HelmetBreathEvent.None;
            }

            state.Phase01 = StepPhase(previous, level, deltaTime);
            return Crossing(previous, state.Phase01);
        }

        /// <summary>
        /// The fog puff's front on the breath order map, from the audible clips: 0 until the exhale clip's audible onset
        /// (<paramref name="sinceExhale"/> seconds after it, negative before), then it blooms to <see cref="PuffReach"/> over
        /// <see cref="ExhaleAudibleSeconds"/> with a fast start (1 - (1 - t)^2, so the first frame already shows), holds,
        /// and recedes over <see cref="InhaleAudibleSeconds"/> from the inhale clip's audible onset
        /// (<paramref name="sinceInhale"/> seconds after it; zero or negative while no inhale is scheduled). NaN reads as
        /// before the onset.
        /// </summary>
        internal static float PuffFront(float sinceExhale, float sinceInhale)
        {
            if (!(sinceExhale > 0f))
                return 0f;

            float open = 1f - VisorFogModel.Clamp01(sinceExhale / ExhaleAudibleSeconds);
            float bloom = 1f - open * open;
            float recede = sinceInhale > 0f ? 1f - VisorFogModel.SmoothStep(0f, InhaleAudibleSeconds, sinceInhale) : 1f;
            return PuffReach * bloom * recede;
        }

        /// <summary>The puff's density where it is full: the level (clamped to [0, 1], NaN as 0) times <see cref="PuffStrength"/>.</summary>
        internal static float PuffWeight(float level) => VisorFogModel.Clamp01(level) * PuffStrength;

        /// <summary>
        /// The puff's helmet-UV rectangle: <see cref="PuffRectWidth"/> by <see cref="PuffRectHeight"/> frame heights centred
        /// on (<see cref="PuffRectCentreU"/>, <see cref="PuffRectCentreV"/>). A non-positive or non-finite aspect reads as 1.
        /// </summary>
        internal static void PuffRect(float aspect, out float u0, out float v0, out float width, out float height)
        {
            width = PuffRectWidth / (VisorFogModel.IsPositiveFinite(aspect) ? aspect : 1f);
            height = PuffRectHeight;
            u0 = PuffRectCentreU - width / 2f;
            v0 = PuffRectCentreV - height / 2f;
        }

        /// <summary>The breath one-shot's volume before the master and Breath Volume: level^<see cref="VolumeExponent"/> * <see cref="VolumeGain"/>.</summary>
        internal static float Volume(float level) =>
            (float)Math.Pow(VisorFogModel.Clamp01(level), VolumeExponent) * VolumeGain;
    }
}
