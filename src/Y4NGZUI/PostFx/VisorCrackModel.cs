using System;

namespace Y4NGZUI
{
    /// <summary>Which crack sound a crack level rise plays.</summary>
    internal enum VisorCrackSound
    {
        None = 0,
        Light = 1,
        Hard = 2,
    }

    /// <summary>The result of feeding one own hit to <see cref="VisorCrackModel.OnHit"/>.</summary>
    internal readonly struct VisorCrackHit
    {
        /// <summary>The crack level before the hit.</summary>
        internal readonly int Previous;

        /// <summary>The crack level after the hit.</summary>
        internal readonly int Level;

        /// <summary>False when the cause cannot crack a visor (drowning, suffocation, abandoned), so the hit changed nothing.</summary>
        internal readonly bool Counted;

        /// <summary>The clip to play: <see cref="VisorCrackSound.None"/> unless the hit made the cracks grow.</summary>
        internal readonly VisorCrackSound Sound;

        internal VisorCrackHit(int previous, int level, bool counted, VisorCrackSound sound)
        {
            Previous = previous;
            Level = level;
            Counted = counted;
            Sound = sound;
        }

        /// <summary>True when this hit raised the crack level.</summary>
        internal bool Rose => Level > Previous;
    }

    /// <summary>
    /// #1882 (R6-C): what the crack composite draws at one instant, its <c>_CrackFront</c> (front, flash, shard, tip).
    /// <see cref="VisorCrackModel.Sample"/> makes it from the time alone.
    /// </summary>
    internal readonly struct VisorCrackLook
    {
        /// <summary>Clear glass: front 0, flash 0, shard 1, tip 0. The composite returns its source exactly.</summary>
        internal static readonly VisorCrackLook Rest = new VisorCrackLook(0f, 0f, 1f, 0f);

        /// <summary>How far the cracks have run, 0 (clear) to <see cref="VisorCrackModel.MaxLevel"/>; exactly the level at rest.</summary>
        internal readonly float Front;

        /// <summary>The rise flash along the cracks and round the impact: 1 at a rise that reached level 3 (else <see cref="VisorCrackModel.FlashSmall"/>), falling to 0.</summary>
        internal readonly float Flash;

        /// <summary>The freed plates' tilt gain: 1 at rest, 1 + <see cref="VisorCrackModel.ShardOvershoot"/> as the front passes the break, settling to 1.</summary>
        internal readonly float Shard;

        /// <summary>The running tip's glint: 1 while the front grows, falling to 0 after it stops growing; 0 while it draws back.</summary>
        internal readonly float Tip;

        internal VisorCrackLook(float front, float flash, float shard, float tip)
        {
            Front = front;
            Flash = flash;
            Shard = shard;
            Tip = tip;
        }
    }

    /// <summary>
    /// The pure rules of the visor cracks: the three damage levels by health, which causes crack the glass, the front
    /// that runs the cracks out to the level (with the rise flash, the break's plate overshoot and the running tip,
    /// <c>crackclips.py</c> <c>state</c>), the heal that draws them back and the repair. A hit only ever raises the level
    /// (<see cref="OnHit"/>); a heal lowers it to the level of the health left (<see cref="OnHealth"/>) and the front
    /// draws back toward the impact at <see cref="RecedeSeconds"/> a level, so full health ends on clear glass.
    /// <see cref="Sample"/> is a function of the time alone, never of drawn frames: hits and heals count while the stage
    /// is off and a late frame never skips the front. Engine-free so the regression rows can link it without Unity.
    /// </summary>
    internal sealed class VisorCrackModel
    {
        /// <summary>Health at or below this gives crack level 1.</summary>
        internal const int Level1Health = 75;

        /// <summary>Health at or below this gives crack level 2.</summary>
        internal const int Level2Health = 45;

        /// <summary>
        /// Health at or below this gives crack level 3: vanilla's critical injury (below 20). Vanilla's own regeneration
        /// stops at 20, so it steps the break down to level 2.
        /// </summary>
        internal const int Level3Health = 19;

        /// <summary>The highest crack level.</summary>
        internal const int MaxLevel = 3;

        /// <summary>Seconds the front takes over level 1, front 0 to 1 (<c>GROW_S[0]</c>).</summary>
        internal const float GrowLevel1Seconds = 0.45f;

        /// <summary>Seconds the front takes over level 2, front 1 to 2 (<c>GROW_S[1]</c>).</summary>
        internal const float GrowLevel2Seconds = 0.60f;

        /// <summary>Seconds the front takes over the break, front 2 to 3 (<c>GROW_S[2]</c>).</summary>
        internal const float GrowBreakSeconds = 0.42f;

        /// <summary>Seconds the rise flash takes to fall from its start to 0 (<c>FLASH_S</c>).</summary>
        internal const float FlashSeconds = 0.30f;

        /// <summary>The flash's start for a rise that stopped below level 3 (<c>FLASH_SMALL</c>); a rise to level 3 starts at 1.</summary>
        internal const float FlashSmall = 0.22f;

        /// <summary>Seconds the plate overshoot takes to settle after the front passes <see cref="BreakFront"/> (<c>SHARD_S</c>).</summary>
        internal const float ShardSeconds = 0.40f;

        /// <summary>How far freed plates overshoot their tilt as the break begins (<c>SHARD_OVER</c>): shard starts at 1 + this.</summary>
        internal const float ShardOvershoot = 0.9f;

        /// <summary>Seconds the running tip's glint takes to die after the front stops (<c>TIP_FADE_S</c>).</summary>
        internal const float TipFadeSeconds = 0.12f;

        /// <summary>The front at which the break begins and plates start to come free.</summary>
        internal const float BreakFront = 2f;

        /// <summary>Seconds the front takes to draw back one level after a heal, so healed cracks retract toward the impact instead of vanishing.</summary>
        internal const float RecedeSeconds = 1.0f;

        /// <summary>Volume scale of the crack clips on the UI audio source.</summary>
        internal const float SfxVolume = 0.8f;

        // The run since the latest change: the front was _anchorFront at _anchorTime and runs toward Level from there
        // (up segment by segment, or down at RecedeSeconds a level after a heal), reaching it at _stopTime. _riseTime and
        // _riseLevel are the latest rise (the flash); _growStopTime is when the front last stopped growing (the tip);
        // _breakTime is the instant the front passes BreakFront on its way to level 3 (the shard). _hasRise false is
        // clear glass (Rest).
        private bool _hasRise;
        private float _anchorFront;
        private float _anchorTime;
        private float _riseTime;
        private int _riseLevel;
        private float _stopTime;
        private float _growStopTime;
        private bool _hasBreak;
        private float _breakTime;

        /// <summary>The current crack level, 0 (clear) to <see cref="MaxLevel"/>.</summary>
        internal int Level { get; private set; }

        /// <summary>The crack level health maps to: 1 at or below 75, 2 at or below 45, 3 at or below 19, else 0. Zero and negative health give 3.</summary>
        internal static int LevelForHealth(int health)
        {
            if (health <= Level3Health)
                return 3;
            if (health <= Level2Health)
                return 2;
            if (health <= Level1Health)
                return 1;
            return 0;
        }

        /// <summary>False only for the causes that harm without a blow: drowning, suffocation and abandoned.</summary>
        internal static bool CracksOnCause(CauseOfDeath cause)
        {
            switch (cause)
            {
                case CauseOfDeath.Drowning:
                case CauseOfDeath.Suffocation:
                case CauseOfDeath.Abandoned:
                    return false;
                default:
                    return true;
            }
        }

        /// <summary>The clip for a level change: none when it did not rise, hard for level 3 or a jump of two levels, else light.</summary>
        internal static VisorCrackSound SoundFor(int from, int to)
        {
            if (to <= from)
                return VisorCrackSound.None;
            if (to >= MaxLevel || to - from >= 2)
                return VisorCrackSound.Hard;
            return VisorCrackSound.Light;
        }

        /// <summary>
        /// Feeds one own hit. A hit never lowers the level (a heal does, <see cref="OnHealth"/>): when
        /// <see cref="LevelForHealth"/> of <paramref name="healthAfter"/> is above the level, the level becomes it and the
        /// run is anchored at the front it has at <paramref name="now"/>, so the front goes on with no jump. When the new
        /// level is above that front the cracks grow: the flash restarts, the tip lights, the clip is chosen from the
        /// higher of the old level and the whole level the front had reached, and a run to 3 that starts at or below
        /// <see cref="BreakFront"/> times the break for when the front passes it. When the front still shows the new
        /// level (it was drawing back after a heal) it stops there and nothing new cracks: no clip, no flash. A hit that
        /// does not raise the level changes nothing, and neither does an excluded cause. A non-finite
        /// <paramref name="now"/> places the change at the anchor instant (0 before any rise), so no time is ever NaN.
        /// </summary>
        internal VisorCrackHit OnHit(int healthAfter, CauseOfDeath cause, float now)
        {
            int previous = Level;
            if (!CracksOnCause(cause))
                return new VisorCrackHit(previous, previous, false, VisorCrackSound.None);

            int target = LevelForHealth(healthAfter);
            if (target <= previous)
                return new VisorCrackHit(previous, previous, true, VisorCrackSound.None);

            float at = IsFinite(now) ? now : _hasRise ? _anchorTime : 0f;
            float front = FrontAt(at);
            Retarget(target, front, at);
            if (target <= front)
                return new VisorCrackHit(previous, target, true, VisorCrackSound.None);

            _riseTime = at;
            _riseLevel = target;
            _growStopTime = _stopTime;
            if (target >= MaxLevel && front <= BreakFront)
            {
                _hasBreak = true;
                _breakTime = at + RunSeconds(front, BreakFront);
            }

            return new VisorCrackHit(previous, target, true, SoundFor(Math.Max(previous, (int)front), target));
        }

        /// <summary>
        /// Feeds the health the local player has now, between hits. When <see cref="LevelForHealth"/> of
        /// <paramref name="health"/> is below the level (a heal), the level drops to it and the run is anchored at the
        /// front it has at <paramref name="now"/>: a front above the new level draws back to it at
        /// <see cref="RecedeSeconds"/> a level and its tip goes dark; a front still growing below it grows on to it. A
        /// break the front has not reached yet is called off; the flash is left to fall. A health whose level is at or
        /// above the current one changes nothing: only a hit raises the level. A non-finite <paramref name="now"/> reads
        /// the anchor instant. Returns the level before.
        /// </summary>
        internal int OnHealth(int health, float now)
        {
            int previous = Level;
            int target = LevelForHealth(health);
            if (target >= previous)
                return previous;

            float at = IsFinite(now) ? now : _anchorTime;
            float front = FrontAt(at);
            Retarget(target, front, at);
            _growStopTime = front > target ? Math.Min(_growStopTime, at) : _stopTime;
            if (_hasBreak && _breakTime > at)
                _hasBreak = false;
            return previous;
        }

        /// <summary>
        /// The whole level the glass shows at <paramref name="now"/>: <see cref="Level"/>, or while the front draws back
        /// above it after a heal, the front rounded up, so the cracks keep drawing until the front reaches the level. 0
        /// is clear glass. A pure function of the time; a non-finite <paramref name="now"/> reads the anchor instant.
        /// </summary>
        internal int ShownLevel(float now)
        {
            if (!_hasRise)
                return Level;

            float front = FrontAt(IsFinite(now) ? now : _anchorTime);
            return Math.Max(Level, (int)Math.Ceiling(front));
        }

        /// <summary>
        /// The look at <paramref name="now"/>, a pure function of the time (it changes no state):
        /// front runs from the anchor toward <see cref="Level"/>, up at <see cref="GrowLevel1Seconds"/>,
        /// <see cref="GrowLevel2Seconds"/>, <see cref="GrowBreakSeconds"/> per unit or down at <see cref="RecedeSeconds"/>
        /// per unit, and is exactly the level from the stop on; flash = max(0, 1 - t / <see cref="FlashSeconds"/>)^2 times
        /// 1 for a rise that reached level 3, else <see cref="FlashSmall"/> (t since the latest rise, at least 0); shard =
        /// 1 + <see cref="ShardOvershoot"/> * max(0, 1 - t / <see cref="ShardSeconds"/>)^2 from the instant the front
        /// passes <see cref="BreakFront"/>, 1 before; tip = 1 until the front stops growing, then
        /// 1 - min(1, t / <see cref="TipFadeSeconds"/>). Before any rise and after <see cref="Repair"/> it is
        /// <see cref="VisorCrackLook.Rest"/>; a non-finite <paramref name="now"/> gives the look at the anchor instant.
        /// </summary>
        internal VisorCrackLook Sample(float now)
        {
            if (!_hasRise)
                return VisorCrackLook.Rest;
            if (!IsFinite(now))
                now = _anchorTime;

            float front = FrontAt(now);

            float flashLeft = Math.Max(0f, 1f - Math.Max(0f, now - _riseTime) / FlashSeconds);
            float flash = flashLeft * flashLeft * (_riseLevel >= MaxLevel ? 1f : FlashSmall);

            float shard = 1f;
            if (_hasBreak && now >= _breakTime)
            {
                float shardLeft = Math.Max(0f, 1f - (now - _breakTime) / ShardSeconds);
                shard = 1f + ShardOvershoot * shardLeft * shardLeft;
            }

            float tip = now < _growStopTime ? 1f : 1f - Math.Min(1f, (now - _growStopTime) / TipFadeSeconds);
            return new VisorCrackLook(front, flash, shard, tip);
        }

        /// <summary>Mends the glass: level 0, every run field cleared, so <see cref="Sample"/> is <see cref="VisorCrackLook.Rest"/> in the same tick. Returns the level it had.</summary>
        internal int Repair()
        {
            int old = Level;
            Level = 0;
            _hasRise = false;
            _anchorFront = 0f;
            _anchorTime = 0f;
            _riseTime = 0f;
            _riseLevel = 0;
            _stopTime = 0f;
            _growStopTime = 0f;
            _hasBreak = false;
            _breakTime = 0f;
            return old;
        }

        /// <summary>
        /// The front at a finite <paramref name="now"/> under the current level: the anchor before or at the anchor
        /// instant, exactly <see cref="Level"/> from the stop on; drawing back, the anchor less one level per
        /// <see cref="RecedeSeconds"/>; growing, the anchor walked forward segment by segment, each segment end snapped to
        /// its whole value.
        /// </summary>
        private float FrontAt(float now)
        {
            if (!_hasRise)
                return 0f;
            if (now >= _stopTime)
                return Level;

            float left = now - _anchorTime;
            if (_anchorFront > Level)
                return Math.Max(Level, _anchorFront - Math.Max(0f, left) / RecedeSeconds);

            float front = _anchorFront;
            while (left > 0f && front < Level)
            {
                int segment = Math.Min(MaxLevel - 1, (int)front);
                float seconds = GrowSeconds(segment);
                float need = (segment + 1 - front) * seconds;
                if (left < need)
                    return front + left / seconds;

                front = segment + 1;
                left -= need;
            }

            return front;
        }

        /// <summary>
        /// Points the run at <paramref name="target"/> from <paramref name="front"/> at <paramref name="at"/>: it grows
        /// at the segment speeds up to a higher level and draws back at <see cref="RecedeSeconds"/> a level to a lower one.
        /// </summary>
        private void Retarget(int target, float front, float at)
        {
            Level = target;
            _hasRise = true;
            _anchorFront = front;
            _anchorTime = at;
            _stopTime = at + (front > target ? (front - target) * RecedeSeconds : RunSeconds(front, target));
        }

        /// <summary>Seconds the front takes from <paramref name="from"/> up to <paramref name="to"/> (a whole front); 0 when it is there already.</summary>
        private static float RunSeconds(float from, float to)
        {
            float seconds = 0f;
            for (int segment = Math.Max(0, (int)from); segment < to; segment++)
                seconds += (segment + 1 - Math.Max(from, segment)) * GrowSeconds(segment);
            return seconds;
        }

        /// <summary>Seconds per unit of front over segment 0 (level 1), 1 (level 2) or 2 (the break).</summary>
        private static float GrowSeconds(int segment)
        {
            switch (segment)
            {
                case 0:
                    return GrowLevel1Seconds;
                case 1:
                    return GrowLevel2Seconds;
                default:
                    return GrowBreakSeconds;
            }
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    }

    /// <summary>When our crack stage takes over from the vanilla crack renderers.</summary>
    internal static class VisorCrackHideRule
    {
        /// <summary>
        /// #1882 (R2): Show Visor is the master of the cracks. They show (ours drawing, sounding, and vanilla's flat ones
        /// left alone) only when Show Visor and Visor Cracks are both on.
        /// </summary>
        internal static bool CracksShown(bool showVisor, bool showCracksRow) => showVisor && showCracksRow;

        /// <summary>
        /// Vanilla <c>HUDManager.visorCracksObject</c> renderers are hidden when the cracks are off (<paramref name="rowOn"/>
        /// is <see cref="CracksShown"/>), or when our stage can draw and has a crack level above 0 (so the vanilla and our
        /// cracks never show together).
        /// </summary>
        internal static bool HidesVanilla(bool rowOn, int level, bool stageAvailable) =>
            !rowOn || (level > 0 && stageAvailable);
    }
}
