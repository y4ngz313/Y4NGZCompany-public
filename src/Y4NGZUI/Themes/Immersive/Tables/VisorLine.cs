namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// A line of the visor map in frame px, y down: the brow rim plus an offset. Between the measured samples the rim is
    /// <see cref="VisorFrameRim"/>'s; past them it runs on straight with the slope of a least-squares line through the last
    /// <see cref="WingFitSamples"/> measured samples of that end (the wing), anchored at the end sample's centre.
    /// </summary>
    internal readonly struct VisorLine
    {
        internal const int WingFitSamples = 4; // layout.json rim.wing_fit_samples

        private static readonly float BrowLeftSlope = Fit(VisorFrameRim.BrowFirst);
        private static readonly float BrowRightSlope = Fit(VisorFrameRim.BrowLast - WingFitSamples + 1);

        private readonly float _offset; // added to the rim's y

        private VisorLine(float offset)
        {
            _offset = offset;
        }

        /// <summary>The brow rim <paramref name="inset"/> px below it.</summary>
        internal static VisorLine Brow(float inset) => new VisorLine(inset);

        internal float Y(float x)
        {
            float start = VisorFrameRim.SampleX(VisorFrameRim.BrowFirst);
            float end = VisorFrameRim.SampleX(VisorFrameRim.BrowLast);
            float wing = 0f;
            if (x < start)
                wing = BrowLeftSlope * (x - start);
            else if (x > end)
                wing = BrowRightSlope * (x - end);

            return VisorFrameRim.BrowY(x) + wing + _offset;
        }

        /// <summary>The slope dy/dx at <paramref name="x"/>: the central difference over x ± 2 px.</summary>
        internal float Slope(float x) => (Y(x + 2f) - Y(x - 2f)) / 4f;

        // The slope of the least-squares line through WingFitSamples consecutive brow samples starting at index first.
        private static float Fit(int first)
        {
            double meanX = 0, meanY = 0;
            for (int i = first; i < first + WingFitSamples; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                meanX += x;
                meanY += VisorFrameRim.BrowY(x);
            }

            meanX /= WingFitSamples;
            meanY /= WingFitSamples;
            double along = 0, spread = 0;
            for (int i = first; i < first + WingFitSamples; i++)
            {
                float x = VisorFrameRim.SampleX(i);
                along += (x - meanX) * (VisorFrameRim.BrowY(x) - meanY);
                spread += (x - meanX) * (x - meanX);
            }

            return (float)(along / spread);
        }
    }
}
