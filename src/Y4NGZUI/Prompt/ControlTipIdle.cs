using System;

namespace Y4NGZUI
{
    /// <summary>
    /// The Idle Fade "Control tips" row on the control tips a theme draws, engine-free: the rule <c>HudIdleFade</c> runs
    /// for the stock control tips, for one view. Hairline's replayed lines and the Immersive column each step one.
    /// <see cref="Mode"/> resolves the row under the master <c>Fade HUD when idle</c> and the pin (<c>[Elements] Control
    /// Tips = Always</c> or a critical prompt up); <see cref="Step"/> moves the view's quiet time and its idle weight, 0
    /// awake to 1 resting, by the Idle Fade timing; <see cref="Effective"/> blends the view's alpha toward the rest by that
    /// weight, never above it. The quiet time is the view's own and never longer than the prompt overlay's, so the
    /// overlay's activity (the composed lines changing, input, a pickup) starts it over; so does a change of what the view
    /// draws (<see cref="Wake"/>). A hidden or empty view clears it. Reads the config; allocates nothing.
    /// </summary>
    internal sealed class ControlTipIdle
    {
        private float _idleFor;

        /// <summary>0 while awake, 1 at rest.</summary>
        internal float Weight { get; private set; }

        /// <summary>The most a resting view shows: Resting Opacity under Fade, 0 under Hide.</summary>
        internal float Rest { get; private set; }

        /// <summary>
        /// The row's mode now: <c>[Idle Fade] Control Tips</c> through <see cref="Resolve"/> with the master
        /// <c>[Idle Fade] Enabled</c> and the pin (<see cref="ControlTipsVisibility.Pinned"/>).
        /// </summary>
        internal static HudIdleMode Mode =>
            Resolve(HudIdleFadeSettings.ControlTips?.Value ?? HudIdleMode.Follow,
                HudIdleFadeSettings.Enabled != null && HudIdleFadeSettings.Enabled.Value, ControlTipsVisibility.Pinned);

        /// <summary>
        /// Never, Fade or Hide, as <c>HudIdleFade</c> resolves the stock control tips: with <paramref name="master"/> off every
        /// mode is Never; on, Follow is Fade, Fade and Hide stay, and every other mode (Never, the row's Vanilla) is Never.
        /// <paramref name="pinned"/>, <c>[Elements] Control Tips = Always</c> or a critical prompt up, is Never whatever the rest says.
        /// </summary>
        internal static HudIdleMode Resolve(HudIdleMode mode, bool master, bool pinned)
        {
            if (pinned || !master)
                return HudIdleMode.Never;
            if (mode == HudIdleMode.Follow)
                return HudIdleMode.Fade;
            return mode == HudIdleMode.Fade || mode == HudIdleMode.Hide ? mode : HudIdleMode.Never;
        }

        /// <summary>
        /// One frame of <paramref name="delta"/> unscaled seconds, the prompt overlay <paramref name="quiet"/> seconds past its
        /// last activity, the ControlTips layer at <paramref name="layer"/> and <paramref name="lines"/> lines laid out. Under
        /// Never, on a hidden layer or with no line the quiet time and the weight clear. Otherwise the quiet time runs on as
        /// <c>HudIdleFade</c> runs it for the stock tips, step for step, and never past the overlay's; from Delay Seconds on
        /// the weight moves toward 1, before it back toward 0, 1 / Fade Seconds a second (at once with no fade), and on the
        /// frame that crosses the delay only the time past it counts.
        /// </summary>
        internal void Step(float delta, float quiet, float layer, int lines)
        {
            HudIdleMode mode = Mode;
            if (mode == HudIdleMode.Never || !(layer > 0f) || lines <= 0)
            {
                Clear();
                return;
            }

            float delay = HudIdleFadeSettings.DelaySeconds?.Value ?? 0f;
            float fadeSeconds = HudIdleFadeSettings.FadeSeconds?.Value ?? 0f;
            Rest = mode == HudIdleMode.Hide ? 0f : HudIdleFadeSettings.RestingOpacity?.Value ?? 0f;
            delta = delta > 0f ? delta : 0f;
            float idle = _idleFor;
            float fade = delta;
            if (idle < delay)
            {
                idle += delta;
                // Only the time past the delay counts toward the fade out.
                if (idle >= delay)
                {
                    fade = idle - delay;
                    idle = delay;
                }
            }
            // The overlay's activity since: its quiet time starts this one over, as a vanilla write starts the stock tips'.
            float overlay = quiet > 0f ? quiet : 0f;
            if (idle > overlay)
            {
                idle = overlay;
                fade = delta;
            }
            _idleFor = idle;

            float goal = idle >= delay ? 1f : 0f;
            float weight = Weight;
            if (weight == goal)
                return;

            float step = fadeSeconds > 0f ? fade / fadeSeconds : 1f;
            Weight = goal > weight ? Math.Min(goal, weight + step) : Math.Max(goal, weight - step);
        }

        /// <summary>
        /// <paramref name="intended"/> as the row shows it: the same float while awake, else blended toward
        /// <see cref="Rest"/> by <see cref="Weight"/>, never above <paramref name="intended"/>.
        /// </summary>
        internal float Effective(float intended)
        {
            float weight = Weight;
            if (weight <= 0f)
                return intended;

            float floor = intended < Rest ? intended : Rest;
            return weight >= 1f ? floor : intended + (floor - intended) * weight;
        }

        /// <summary>The view's own activity, what it draws changing: the quiet time starts over and the weight eases back.</summary>
        internal void Wake() => _idleFor = 0f;

        /// <summary>Awake with no quiet time: a view built again, hidden or empty, or a mode that does not idle.</summary>
        internal void Clear()
        {
            _idleFor = 0f;
            Weight = 0f;
        }
    }
}
