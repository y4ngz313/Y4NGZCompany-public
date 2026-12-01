using System;

namespace Y4NGZUI
{
    /// <summary>
    /// How the visor glass gives way at the ship terminal, as plain maths. The glass stage keeps one ease, 0 away from the
    /// terminal and 1 at it, moved by <see cref="Step"/> over <see cref="EaseSeconds"/> of real time; the rim bend drawn is
    /// <see cref="RimBend"/> and the glare drawn is <see cref="Glare"/>, so the view stops bending and the glare halves
    /// while the saved <c>[Helmet]</c> values stay as they are. Linked into the regression rows, so no game types here.
    /// </summary>
    internal static class VisorTerminalGlass
    {
        internal const float EaseSeconds = 0.25f; // a full swing of the ease (0 to 1) takes this long
        internal const float GlareShare = 0.5f; // the share of the configured glare that is left at the terminal

        /// <summary>
        /// <paramref name="ease"/> moved toward 1 (<paramref name="atTerminal"/>) or 0 by <paramref name="unscaledDeltaTime"/> /
        /// <see cref="EaseSeconds"/>, within 0 to 1; unchanged when the time is not above 0 (NaN included). 0 while the stage
        /// is not <paramref name="active"/>: nothing is drawn then, so nothing can be left over.
        /// </summary>
        internal static float Step(float ease, bool active, bool atTerminal, float unscaledDeltaTime)
        {
            if (!active)
                return 0f;
            if (!(unscaledDeltaTime > 0f))
                return ease;

            float step = unscaledDeltaTime / EaseSeconds;
            return atTerminal ? Math.Min(1f, ease + step) : Math.Max(0f, ease - step);
        }

        /// <summary>The configured rim bend, flattened to 0 as <paramref name="ease"/> reaches 1.</summary>
        internal static float RimBend(float configured, float ease) => configured * (1f - ease);

        /// <summary>The configured glare, cut to <see cref="GlareShare"/> of it as <paramref name="ease"/> reaches 1.</summary>
        internal static float Glare(float configured, float ease) => configured * (1f - (1f - GlareShare) * ease);
    }
}
