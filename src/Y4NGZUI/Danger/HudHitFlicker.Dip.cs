namespace Y4NGZUI
{
    /// <summary>What a hit did to the hit flicker (<see cref="HudHitDip.Hit"/>).</summary>
    internal enum HudHitStart
    {
        /// <summary>The kick's gap refused it on the stock HUD: no sound, the running dip as it was.</summary>
        Refused = 0,
        /// <summary>The HUD is hidden: no sound, no dip.</summary>
        Hidden,
        /// <summary>The flicker waits for the HUD the hit woke (a hit while it waits raises its strength): nothing plays yet.</summary>
        Waking,
        /// <summary>A newly picked hit sound (re)started on its voice; the dip follows what of it is heard.</summary>
        Started,
        /// <summary>The picked hit sound's clip has not loaded: no sound, no dip.</summary>
        Missing,
    }

    /// <summary>
    /// The hit flicker as one event with its sound, engine-free: the glue (<see cref="HudHitFlicker"/>) hands in the sound
    /// driver, the unscaled time, the HUD's state and a random draw, and routes <see cref="Factor"/> or
    /// <see cref="Brightness"/>. A hit the flicker takes (<see cref="Takes"/>) restarts one of the three hit sounds, picked
    /// by the draw, on <see cref="HudVoice.Hit"/>, and the dip with it, at the heavier of the hit's strength and the running
    /// dip's while that one's sound still plays. The dip is on exactly while the voice reports the sound heard at
    /// 0 &lt;= samples &lt; length (<see cref="IHudSoundOut.TryHeard"/>; below 0 before its first heard sample): it starts
    /// on the first heard sample and ends with the last, once. The run ends there, or as soon as the voice plays nothing
    /// (TryHeard false), and never starts when the sound does not (<see cref="HudHitStart.Missing"/>). A hit that finds the
    /// HUD resting (showing false) starts nothing until the HUD shows or <see cref="HudHitFlicker.MaxWakeSeconds"/> passed;
    /// a hit meanwhile raises the strength. No allocation.
    /// </summary>
    internal sealed class HudHitDip
    {
        private enum Phase { Idle, Waking, Playing }

        private Phase _phase;
        private float _wokeAt; // the time of the hit that started the wait

        /// <summary>The strength01 of the running or waiting dip (the heaviest hit it took).</summary>
        internal float Strength { get; private set; }

        /// <summary>The hit sound the last hit that started or woke the flicker picked.</summary>
        internal HudSound Sound { get; private set; }

        /// <summary>A dip waits, plays its sound or shows.</summary>
        internal bool Running => _phase != Phase.Idle;

        /// <summary>The flicker waits for the HUD its hit woke.</summary>
        internal bool Waking => _phase == Phase.Waking;

        /// <summary>The dip shows, as of the last <see cref="Step"/>.</summary>
        internal bool On { get; private set; }

        /// <summary>HUD opacity's dip factor on the stock HUD now: 1 - <see cref="HudHitFlicker.Depth"/> while the dip shows, else 1.</summary>
        internal float Factor => On ? 1f - HudHitFlicker.Depth(Strength) : 1f;

        /// <summary>The Immersive frame's display brightness now: <see cref="HudHitFlicker.LowestFor"/> while the dip shows, else 1.</summary>
        internal float Brightness => On ? HudHitFlicker.LowestFor(Strength) : 1f;

        /// <summary>
        /// Whether a survived own hit of <paramref name="damage"/> jolts the helmet at all (the kick, the knock and the HUD
        /// flicker with its sound): <c>[Helmet] Hit Jolt</c> on, helmet immersion on and damage above 0.
        /// </summary>
        internal static bool Jolts(bool hitJolt, bool immersion, int damage) => hitJolt && immersion && damage > 0;

        /// <summary>Whether a jolting hit reaches the flicker: every one while the Immersive frame draws, else one the kick's gap accepted.</summary>
        internal static bool Takes(bool accepted, bool frameRoute) => accepted || frameRoute;

        /// <summary>The hit sound's index, 0..2, for a draw in 0..1 (outside it and not a number clamp).</summary>
        internal static int Pick(float draw01)
        {
            int index = draw01 > 0f ? (int)(draw01 * HudSounds.HitCount) : 0;
            return index < HudSounds.HitCount ? index : HudSounds.HitCount - 1;
        }

        /// <summary>
        /// A jolting hit of <paramref name="strength01"/> at <paramref name="now"/>: refused unless <see cref="Takes"/>, nothing
        /// while the HUD is hidden (<paramref name="hudShown"/>), the strength raised while the flicker waits, else a newly
        /// picked sound (<paramref name="draw01"/>) restarts with the dip, at once while the HUD <paramref name="showing"/>,
        /// otherwise after the wake (the voice silent meanwhile).
        /// </summary>
        internal HudHitStart Hit(IHudSoundOut output, float now, float strength01, bool accepted, bool frameRoute, bool hudShown,
            bool showing, float draw01)
        {
            if (!Takes(accepted, frameRoute))
                return HudHitStart.Refused;
            if (!hudShown)
                return HudHitStart.Hidden;

            float strength = HudHitFlicker.Clamp01(strength01);
            if (_phase == Phase.Waking)
            {
                if (strength > Strength)
                    Strength = strength;
                return HudHitStart.Waking;
            }

            Strength = _phase == Phase.Playing && Strength > strength ? Strength : strength;
            Sound = HudSounds.Hit(Pick(draw01));
            if (showing)
                return Start(output);

            output.Stop(HudVoice.Hit);
            _phase = Phase.Waking;
            _wokeAt = now;
            On = false;
            return HudHitStart.Waking;
        }

        /// <summary>
        /// One frame: a waiting flicker starts its sound once the HUD <paramref name="showing"/> or the wake ran out; a playing
        /// one shows the dip while the sound is heard short of its length and ends once it is heard to its length or the
        /// voice plays nothing.
        /// </summary>
        internal void Step(IHudSoundOut output, float now, bool showing)
        {
            if (_phase == Phase.Waking)
            {
                if (now - _wokeAt >= HudHitFlicker.MaxWakeSeconds || showing)
                    Start(output);
                return;
            }

            if (_phase != Phase.Playing)
                return;

            bool playing = output.TryHeard(HudVoice.Hit, out int samples, out int length);
            On = playing && samples >= 0 && samples < length;
            if (!playing || samples >= length)
                _phase = Phase.Idle;
        }

        /// <summary>Ends the flicker at once and stops the hit sound: nothing plays or dims after it.</summary>
        internal void Clear(IHudSoundOut output)
        {
            output.Stop(HudVoice.Hit);
            _phase = Phase.Idle;
            On = false;
            Strength = 0f;
        }

        private HudHitStart Start(IHudSoundOut output)
        {
            On = false;
            if (!output.Play(HudVoice.Hit, Sound, false))
            {
                _phase = Phase.Idle;
                return HudHitStart.Missing;
            }

            _phase = Phase.Playing;
            return HudHitStart.Started;
        }
    }

    /// <summary>
    /// The gap that keeps a burst of hits to one helmet kick, one knock sound and, on the stock HUD, one hit flicker: a hit
    /// closer than <see cref="Seconds"/> to the last accepted one is refused unless it is stronger than that one. A refused
    /// hit does not move the timer. <c>default</c> accepts its first hit. Engine-free.
    /// </summary>
    internal struct HelmetHitGap
    {
        internal const float Seconds = 0.8f;

        private bool _any;
        private float _time;
        private float _strength;

        /// <summary>True, and recorded as the last accepted hit, when a hit of <paramref name="strength"/> at <paramref name="now"/> may kick.</summary>
        internal bool Accepts(float now, float strength)
        {
            if (_any && now - _time < Seconds && !(strength > _strength))
                return false;

            _any = true;
            _time = now;
            _strength = strength;
            return true;
        }

        /// <summary>The seconds left of the gap at <paramref name="now"/>, as of the last accepted hit.</summary>
        internal float Left(float now) => Seconds - (now - _time);
    }
}
