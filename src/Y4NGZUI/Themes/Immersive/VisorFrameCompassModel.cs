using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame compass group's rules that need no engine: when the strip shows and what the strip and the clock each draw
    /// at, what the strip draws while it is hidden, the clock icon's box, the text size for a cap height, and the rectangles
    /// the ink, the light and its pulses take. Engine-free.
    /// </summary>
    internal static class VisorFrameCompassModel
    {
        internal const float SunBox = 32f; // the clock icon's longer side, frame px: the approved mock's sun with its rays
        internal const float CapRatio = 0.70f; // cap height per font size when the face reports none: the mock's text size

        /// <summary>
        /// The marks the strip draws facing <paramref name="headingDegrees"/>: none while the strip is hidden, else every mark
        /// <see cref="VisorFrameLayout.BuildMarks"/> places left of <paramref name="clockStartX"/>. The baseline draws exactly
        /// while the strip shows; the clock and its icon keep their place either way.
        /// </summary>
        internal static int Marks(bool compassShown, float headingDegrees, float clockStartX, VisorFrameMark[] buffer) =>
            compassShown ? VisorFrameLayout.BuildMarks(headingDegrees, clockStartX, buffer) : 0;

        /// <summary>The facing in degrees from the clock view's heading <paramref name="uv"/> (yaw / 360).</summary>
        internal static float HeadingOf(float uv) => uv * 360f;

        /// <summary>
        /// The ship has landed on this client: its doors are enabled (from touchdown in the landing sequence), it is not
        /// leaving (from the lever pull or the automatic departure) and the ship phase is over. Orbit, the loading screen, the
        /// descent and the take-off are not landed; a landed moon is, the Company included.
        /// </summary>
        internal static bool Landed(bool doorsEnabled, bool shipLeaving, bool inShipPhase) =>
            doorsEnabled && !shipLeaving && !inShipPhase;

        /// <summary>The strip (baseline, ticks, letters) shows: the ship has landed and Compass Visibility is not Hidden.</summary>
        internal static bool StripShown(bool landed, bool hidesCompass) => landed && !hidesCompass;

        /// <summary>
        /// The strip's alpha: <paramref name="compassAlpha"/> (the compass's own, its idle fade with HUD opacity) while it
        /// shows, else 0. The clock's alpha never reaches it.
        /// </summary>
        internal static float StripAlpha(bool stripShown, float compassAlpha) => stripShown ? compassAlpha : 0f;

        /// <summary>
        /// The clock text and icon's alpha: <paramref name="clockAlpha"/> while the quota animator shows the clock
        /// (<paramref name="clockVisible"/>), else 0.
        /// </summary>
        internal static float ClockAlpha(bool clockVisible, float clockAlpha) => clockVisible ? clockAlpha : 0f;

        /// <summary>
        /// The compass group's alpha: the larger of <paramref name="stripAlpha"/> and the clock's (<see cref="ClockAlpha"/>).
        /// The strip and the clock each draw under it at their <see cref="Share"/> of it, so each shows at its own alpha and
        /// the HUD opacity both carry applies once.
        /// </summary>
        internal static float GroupAlpha(bool clockVisible, float clockAlpha, float stripAlpha) =>
            Math.Max(stripAlpha, ClockAlpha(clockVisible, clockAlpha));

        /// <summary>A part's <paramref name="alpha"/> as a share of the group's <paramref name="groupAlpha"/>; 0 while the group is 0.</summary>
        internal static float Share(float alpha, float groupAlpha) => groupAlpha > 0f ? alpha / groupAlpha : 0f;

        /// <summary>
        /// The font size whose cap height is <paramref name="cap"/> px for a face's cap line, point size and scale;
        /// <see cref="CapRatio"/> when the face reports none.
        /// </summary>
        internal static float FontSizeForCap(float cap, float capLine, float pointSize, float faceScale)
        {
            float ratio = capLine > 0f && pointSize > 0f && faceScale > 0f ? capLine / pointSize * faceScale : CapRatio;
            return cap / ratio;
        }

        /// <summary>
        /// The rectangle the compass group covers: the strip from end to end, from the upper rail's top edge at its highest
        /// point down past the letters, the lower rail, the clock and its icon, grown by <paramref name="margin"/>.
        /// </summary>
        internal static void Bounds(float margin, out float left, out float top, out float right, out float bottom)
        {
            float highest = VisorFrameLayout.CompassBaseY(VisorFrameLayout.StripLeft);
            float lowest = highest;
            for (int i = 0; i < VisorFrameRim.Samples; i++)
                Extend(VisorFrameRim.SampleX(i), ref highest, ref lowest);
            Extend(VisorFrameLayout.StripRight, ref highest, ref lowest);

            float letters = VisorFrameLayout.LetterRowTop + VisorFrameLayout.LetterCap;
            float clock = VisorFrameLayout.ClockRowTop + Math.Max(VisorFrameLayout.ClockCap, VisorFrameLayout.ClockCap / 2f + SunBox / 2f);
            float rail = VisorFrameLayout.LowerRailGap + Math.Max(VisorFrameLayout.LowerRailWidth / 2f, VisorFrameLayout.NotchFoot);
            left = VisorFrameLayout.StripLeft - margin;
            right = VisorFrameLayout.StripRight + margin;
            top = highest - VisorFrameLayout.CompassLineWidth / 2f - margin;
            bottom = lowest + Math.Max(Math.Max(letters, clock), rail) + margin;
        }

        /// <summary>
        /// The rectangle the group draws in at <paramref name="clock"/>, grown by <paramref name="margin"/>: the strip's
        /// (<see cref="Bounds"/>) while <paramref name="stripShows"/>, the clock's (<see cref="ClockBounds"/>) while
        /// <paramref name="clockShows"/>, their union while both do; false and an empty box while neither does.
        /// </summary>
        internal static bool DrawnBounds(bool stripShows, bool clockShows, in VisorFrameClock clock, float margin,
            out float left, out float top, out float right, out float bottom)
        {
            left = top = right = bottom = 0f;
            if (stripShows)
                Bounds(margin, out left, out top, out right, out bottom);
            if (clockShows)
            {
                ClockBounds(clock, margin, out float clockLeft, out float clockTop, out float clockRight, out float clockBottom);
                left = stripShows ? Math.Min(left, clockLeft) : clockLeft;
                top = stripShows ? Math.Min(top, clockTop) : clockTop;
                right = stripShows ? Math.Max(right, clockRight) : clockRight;
                bottom = stripShows ? Math.Max(bottom, clockBottom) : clockBottom;
            }

            return stripShows || clockShows;
        }

        /// <summary>
        /// The clock group's rectangle at <paramref name="clock"/>: the icon's box to the text's right end, its text row and
        /// icon, grown by its lean and <paramref name="margin"/>.
        /// </summary>
        internal static void ClockBounds(in VisorFrameClock clock, float margin,
            out float left, out float top, out float right, out float bottom)
        {
            float lean = Math.Abs(clock.Slope) * (clock.Right - clock.SunX + SunBox / 2f) / 2f;
            left = clock.SunX - SunBox / 2f - margin;
            right = clock.Right + margin;
            top = Math.Min(clock.TextTop, clock.SunY - SunBox / 2f) - lean - margin;
            bottom = Math.Max(clock.TextTop + VisorFrameLayout.ClockCap, clock.SunY + SunBox / 2f) + lean + margin;
        }

        private static void Extend(float x, ref float highest, ref float lowest)
        {
            if (x < VisorFrameLayout.StripLeft || x > VisorFrameLayout.StripRight)
                return;
            float y = VisorFrameLayout.CompassBaseY(x);
            highest = Math.Min(highest, y);
            lowest = Math.Max(lowest, y);
        }
    }
}
