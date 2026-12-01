using System.Globalization;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// Where the frame's health number sits and how it leans, in frame px, y down: its right edge, baseline and cap
    /// height, the slant of its baseline (the brow line's at the right edge), and the tighter spacing "100" takes to
    /// keep clear of the authored cross left of it; and the text of the numbers 0 to <see cref="MaxNumber"/> the frame
    /// draws (the health number and the hotbar bars'). Engine-free.
    /// </summary>
    internal static class VisorHealthNumber
    {
        internal const float Right = 147.4f;
        internal const float Cap = 27.4f;

        /// <summary>The baseline's y at <see cref="Right"/>: 9.143 under the health track's line there.</summary>
        internal static float Baseline => VisorVitalsTexts.TrackY(Right) + 9.143f;

        /// <summary>The health from which the number has three digits: only "100" is wide enough to crowd the cross.</summary>
        internal const int ThreeDigitFrom = 100;

        /// <summary>The largest number <see cref="Text"/> holds: three digits.</summary>
        internal const int MaxNumber = 999;

        private static readonly string[] Texts = new string[MaxNumber + 1];

        private const int ThreeDigitGaps = 2;

        /// <summary>The baseline's slope dy/dx: the brow line's at <see cref="Right"/>, run on past its measured samples.</summary>
        internal static float Slope => VisorLine.Brow(0f).Slope(Right);

        /// <summary>
        /// The clear space between the cross's right ink edge and the number's left ink edge: both dark edges
        /// (<see cref="VisorFrameEdge.TextWidth"/> at <see cref="Cap"/>) and 1 px between them.
        /// </summary>
        internal static float Gap => 2f * VisorFrameEdge.TextWidth(Cap) + 1f;

        /// <summary>The baseline's y at frame x <paramref name="x"/>: a rise to the left, since the brow line falls to the right.</summary>
        internal static float BaselineAt(float x) => Baseline + Slope * (x - Right);

        /// <summary>The top of the cap line at the left end of a number <paramref name="width"/> wide, the highest point of its box.</summary>
        internal static float Top(float width) => BaselineAt(Right - width) - Cap;

        /// <summary>
        /// The right ink edge of the cross in a <paramref name="part"/> (the static vitals part): the largest x of its ink
        /// vertices left of <see cref="Right"/> and above the baseline where the part draws, its authored y moved by
        /// <see cref="VisorFrameLayout.TopLineShift"/>. The rest of the part's ink left of the number lies below its baseline.
        /// Negative infinity when there is none.
        /// </summary>
        internal static float CrossRight(VisorMeshPart part)
        {
            float baseline = Baseline;
            float right = float.NegativeInfinity;
            for (int i = 0; i < part.Positions.Length; i++)
            {
                float x = part.Positions[i].x;
                float y = -part.Positions[i].y + VisorFrameLayout.TopLineShift;
                if (part.BandOf(i) == VisorMeshPart.InkBand && x < Right && y < baseline && x > right)
                    right = x;
            }

            return right;
        }

        /// <summary>
        /// The extra advance after each digit of "100", frame px: 0 while its left end, <paramref name="width"/> left of
        /// <see cref="Right"/>, already clears <paramref name="crossRight"/> by <see cref="Gap"/>, else the negative
        /// spacing that takes the overlap out of the two gaps between its digits.
        /// </summary>
        internal static float Spacing(float width, float crossRight)
        {
            float overlap = crossRight + Gap - (Right - width);
            return overlap > 0f ? -overlap / ThreeDigitGaps : 0f;
        }

        /// <summary>
        /// <paramref name="number"/> (0..<see cref="MaxNumber"/>) as text, made the first time it is asked for and kept, so a
        /// number written again allocates nothing.
        /// </summary>
        internal static string Text(int number) =>
            Texts[number] ?? (Texts[number] = number.ToString(CultureInfo.InvariantCulture));
    }
}
