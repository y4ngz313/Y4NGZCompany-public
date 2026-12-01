using System.Globalization;
using System.Text;

namespace Y4NGZUI.Themes.Hairline
{
    /// <summary>
    /// #1523 (H1): the Hairline clock's text rules. Vanilla stays the only time writer; these turn its
    /// clock text into one line and format the ship's departure time the way <c>HUDManager.SetClock</c>
    /// formats the clock. Engine-free (no <c>UnityEngine</c>), so off-engine harnesses link this file
    /// and run the real rules.
    /// </summary>
    internal static class HairlineClockFormat
    {
        /// <summary>The sub line's label, in front of the departure time.</summary>
        internal const string LeavesLabel = "LEAVES ";

        /// <summary>The sub line's prefix while vanilla shows its ship-leaving icon (a Hairline font glyph).</summary>
        internal const string LeavingPrefix = "\u26A0 ";

        /// <summary>The clock text from midnight on: vanilla's <c>"12:00 \n AM"</c> on one line.</summary>
        internal const string Midnight = "12:00 AM";

        // HUDManager.SetClock: the day starts at 6:00 AM, and from 24:00 on the clock reads midnight.
        private const int DayStartMinutes = 360;
        private const float MidnightElapsedMinutes = 1440f - DayStartMinutes;

        /// <summary>
        /// Vanilla's clock text on one line. <c>HUDManager.SetClock</c> writes <c>"7:42\nAM"</c> (and
        /// <c>"12:00 \n AM"</c> at midnight): every whitespace run becomes one space, with none at
        /// either end. Null reads as empty.
        /// </summary>
        internal static string OneLine(string vanilla)
        {
            if (string.IsNullOrEmpty(vanilla))
                return string.Empty;

            var line = new StringBuilder(vanilla.Length);
            bool pendingSpace = false;
            for (int i = 0; i < vanilla.Length; i++)
            {
                char c = vanilla[i];
                if (char.IsWhiteSpace(c))
                {
                    pendingSpace = line.Length > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    line.Append(' ');
                    pendingSpace = false;
                }
                line.Append(c);
            }
            return line.ToString();
        }

        /// <summary>
        /// <paramref name="normalizedTime"/> of a <paramref name="numberOfHours"/>-hour day as
        /// <c>HUDManager.SetClock</c> formats it on one line (its <c>createNewLine: false</c> form, also
        /// what <c>GetClockTimeFormatted</c> gives the early-departure warning): <c>"7:42 AM"</c>,
        /// <c>"11:57 PM"</c>, and <see cref="Midnight"/> from 24:00 on. A negative time reads as the
        /// day's start; NaN, an infinity or no hours give an empty string.
        /// </summary>
        internal static string FormatTime(float normalizedTime, float numberOfHours)
        {
            if (!(numberOfHours > 0f) || float.IsNaN(normalizedTime) || float.IsInfinity(normalizedTime)
                || float.IsInfinity(numberOfHours))
                return string.Empty;

            float elapsed = normalizedTime * (60f * numberOfHours);
            if (elapsed >= MidnightElapsedMinutes)
                return Midnight;

            int minutes = (elapsed > 0f ? (int)elapsed : 0) + DayStartMinutes;
            int hours = minutes / 60;
            string suffix = hours < 12 ? " AM" : " PM";
            if (hours > 12)
                hours %= 12;
            return hours.ToString(CultureInfo.InvariantCulture) + ":"
                + (minutes % 60).ToString("00", CultureInfo.InvariantCulture) + suffix;
        }

        /// <summary>
        /// The sub line under the rule: <c>"LEAVES 11:57 PM"</c>, prefixed with the warning glyph while
        /// <paramref name="leaving"/> (vanilla shows its ship-leaving icon). Empty without a time.
        /// </summary>
        internal static string DepartureLine(string time, bool leaving)
        {
            if (string.IsNullOrEmpty(time))
                return string.Empty;
            return leaving ? LeavingPrefix + LeavesLabel + time : LeavesLabel + time;
        }
    }
}
