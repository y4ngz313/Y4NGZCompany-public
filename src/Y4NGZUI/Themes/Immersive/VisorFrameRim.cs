using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The Immersive frame's two rim lines in frame px: the game view with the helmet at rest on a 2560 x 1440 screen,
    /// origin top left, x right, y down. <see cref="BrowY"/> is the lower edge of the helmet's lit brow band, the line
    /// the compass hangs under; <see cref="ChinY"/> is the top of the helmet's lit chin lip, the line the hotbar stands
    /// on.
    /// <para>
    /// Measured on two game stills at 2560 x 1440, one outdoors and one in the ship, with the helmet at rest, the
    /// Hairline theme and Helmet Immersion on, on 2026-11-12: each table is the mean of the two stills' lines, smoothed
    /// over 20 px. The chin table was raised 3.8 px on 2026-11-13 to the visible lip transition (the midpoint of the
    /// scene-to-lit-lip rise) measured on plain Pilot stills (orbit and Assurance), the helmet at rest. Sample i sits at
    /// screen x = (i + 0.5) / 64 * 2560 on a 2560 x 1440 screen at rest;
    /// <see cref="VisorGlassPoseModel.FramePoint"/> and <see cref="VisorGlassPoseModel.PlaneScale"/> carry screen px into
    /// helmet space, so the lines keep their size against the helmet at any aspect. Re-measure both tables if the
    /// helmet model changes.
    /// </para>
    /// <para>
    /// The frame does not use <see cref="VisorGlassEdgeModel"/>'s tables; it carries its own measured lines.
    /// </para>
    /// </summary>
    internal static class VisorFrameRim
    {
        internal const float FrameWidth = 2560f; // frame px across the view
        internal const float FrameHeight = 1440f; // frame px down the view
        internal const int Samples = 64; // values per table, sample i at x = (i + 0.5) / Samples * FrameWidth
        internal const int ChinFirst = 17; // first measured Chin sample, x 700
        internal const int ChinLast = 46; // last measured Chin sample, x 1860

        internal const int BrowFirst = 10; // first measured Brow sample, x 420
        internal const int BrowLast = 54; // last measured Brow sample, x 2180
        private const double SlopeStep = 2.0; // half the span of the central difference, px

        // The lit brow band's lower edge, frame heights below the top of the frame; 0 outside samples 10..54.
        private static readonly float[] Brow =
        {
            0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f,
            0.00000f, 0.00000f, 0.02691f, 0.02990f, 0.03311f, 0.03652f, 0.03997f, 0.04351f,
            0.04746f, 0.05093f, 0.05438f, 0.05780f, 0.06100f, 0.06428f, 0.06805f, 0.07148f,
            0.07476f, 0.07810f, 0.08082f, 0.08184f, 0.08249f, 0.08327f, 0.08334f, 0.08379f,
            0.08464f, 0.08472f, 0.08484f, 0.08578f, 0.08515f, 0.08247f, 0.07917f, 0.07590f,
            0.07262f, 0.06938f, 0.06573f, 0.06227f, 0.05902f, 0.05579f, 0.05252f, 0.04928f,
            0.04583f, 0.04278f, 0.04087f, 0.03904f, 0.03729f, 0.03554f, 0.03394f, 0.00000f,
            0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f,
        };

        // The lit chin lip's top, frame heights above the bottom of the frame; 0 outside samples 17..46.
        private static readonly float[] Chin =
        {
            0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f,
            0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f,
            0.00000f, 0.01375f, 0.01820f, 0.02549f, 0.03452f, 0.04415f, 0.05368f, 0.06212f,
            0.06972f, 0.07670f, 0.08241f, 0.08720f, 0.09076f, 0.09320f, 0.09511f, 0.09506f,
            0.09443f, 0.09327f, 0.08989f, 0.08594f, 0.08106f, 0.07506f, 0.06883f, 0.06285f,
            0.05646f, 0.04957f, 0.04253f, 0.03520f, 0.02735f, 0.01992f, 0.01557f, 0.00000f,
            0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f,
            0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f, 0.00000f,
        };

        /// <summary>Frame x of sample <paramref name="index"/>'s centre: (index + 0.5) / <see cref="Samples"/> * <see cref="FrameWidth"/>.</summary>
        internal static float SampleX(int index) => (index + 0.5f) / Samples * FrameWidth;

        /// <summary>
        /// The brow line's y at frame x <paramref name="x"/>, linear between samples. Left of sample 10 and right of
        /// sample 54 the line holds that sample's value, so it runs on flat; NaN reads as the left end.
        /// </summary>
        internal static float BrowY(float x) => (float)BrowAt(x);

        /// <summary>
        /// The chin line's y at frame x <paramref name="x"/>: <see cref="FrameHeight"/> minus the chin's height, linear
        /// between samples. Left of sample 17 and right of sample 46 the line holds that sample's value, so it runs on
        /// flat; NaN reads as the left end.
        /// </summary>
        internal static float ChinY(float x) => (float)ChinAt(x);

        /// <summary>The brow line's slope dy/dx at <paramref name="x"/>: the central difference over x ± 2 px.</summary>
        internal static float BrowSlope(float x) => (float)((BrowAt(x + SlopeStep) - BrowAt(x - SlopeStep)) / (2.0 * SlopeStep));

        /// <summary>The chin line's slope dy/dx at <paramref name="x"/>: the central difference over x ± 2 px.</summary>
        internal static float ChinSlope(float x) => (float)((ChinAt(x + SlopeStep) - ChinAt(x - SlopeStep)) / (2.0 * SlopeStep));

        private static double BrowAt(double x) => Value(Brow, BrowFirst, BrowLast, x) * FrameHeight;

        private static double ChinAt(double x) => FrameHeight - Value(Chin, ChinFirst, ChinLast, x) * FrameHeight;

        // The table read at sample position f = x / FrameWidth * Samples - 0.5, with f held inside [first, last].
        private static double Value(float[] table, int first, int last, double x)
        {
            double f = x / FrameWidth * Samples - 0.5;
            if (!(f > first))
                f = first;
            else if (f > last)
                f = last;

            int i0 = (int)f;
            int i1 = i0 < last ? i0 + 1 : last;
            return table[i0] + (table[i1] - table[i0]) * (f - i0);
        }
    }
}
