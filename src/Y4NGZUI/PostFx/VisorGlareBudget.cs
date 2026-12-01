using System;

namespace Y4NGZUI
{
    /// <summary>
    /// The glare's light budget as plain maths, an eye-adaptation rule. The glass stage reads back the mean linear luma of
    /// its smallest glare level (the frame's bright-pass, blurred; measured before any strength applies, so the scale
    /// cannot feed back into what it measures) and scales the veil, the streak and the scratches by <see cref="Scale"/>,
    /// eased by <see cref="Ease"/>. A small bright light in a dark frame keeps full strength; a frame full of bright
    /// surface gets the glare a modest light would give. Linked into the regression rows, so no game types here.
    /// </summary>
    internal static class VisorGlareBudget
    {
        // The mean linear luma of the smallest glare level that still keeps full strength: a lamp in a dark ship or room and
        // an overcast sky stay under it; a brightly lit room is held near 0.45 and a frame of bright snow lower.
        internal const float Budget = 0.012f;
        internal const float EaseSeconds = 0.5f; // a full swing of the scale (1 to 0) takes this long
        internal const float FallbackScale = 0.5f; // the fixed scale where the GPU cannot read the level back
        internal const int ReadbackInterval = 6; // frames between two measurements
        internal const int ReadbackTimeoutFrames = 120; // a measurement not answered within this many frames counts as failed
        internal const int MaxReadbackFailures = 3; // this many failures in a row and the stage keeps FallbackScale
        internal const int Bands = 4; // the log names the scale in quarter steps
        internal const float LogMargin = 0.05f; // a later log line needs the scale this far outside the quarter step last logged
        internal const float LogQuietSeconds = 2f; // and this long since the last line

        /// <summary>
        /// The glare scale for a measured <paramref name="mean"/>: <c>min(1, Budget / mean)</c>; 1 for a mean that is not
        /// above <see cref="Budget"/> (NaN included), 0 for an infinite one.
        /// </summary>
        internal static float Scale(float mean) => mean > Budget ? Budget / mean : 1f;

        /// <summary>
        /// <paramref name="current"/> moved toward <paramref name="target"/> by <paramref name="deltaTime"/> /
        /// <see cref="EaseSeconds"/>, never past it; unchanged when <paramref name="deltaTime"/> is not above 0.
        /// </summary>
        internal static float Ease(float current, float target, float deltaTime)
        {
            float step = deltaTime > 0f ? deltaTime / EaseSeconds : 0f;
            return current < target ? Math.Min(target, current + step) : Math.Max(target, current - step);
        }

        /// <summary>The quarter step <paramref name="scale"/> is in: <see cref="Bands"/> at 1 or above, 0 below a quarter.</summary>
        internal static int Band(float scale) => scale >= 1f ? Bands : scale > 0f ? (int)(scale * Bands) : 0;

        /// <summary>
        /// Whether the scale's log line is due: the first line always (<paramref name="loggedBand"/> below 0, the step last
        /// logged); after it only when <paramref name="scale"/> has settled on <paramref name="target"/>, lies at least
        /// <see cref="LogMargin"/> outside step <paramref name="loggedBand"/>, and <paramref name="secondsSinceLog"/> is at
        /// least <see cref="LogQuietSeconds"/>. A scale resting on a step's edge therefore logs once.
        /// </summary>
        internal static bool LogDue(float scale, float target, int loggedBand, float secondsSinceLog)
        {
            if (loggedBand < 0)
                return true;
            if (scale != target || !(secondsSinceLog >= LogQuietSeconds))
                return false;

            float low = (float)loggedBand / Bands;
            float high = loggedBand >= Bands ? float.PositiveInfinity : (float)(loggedBand + 1) / Bands;
            return scale <= low - LogMargin || scale >= high + LogMargin;
        }
    }
}
