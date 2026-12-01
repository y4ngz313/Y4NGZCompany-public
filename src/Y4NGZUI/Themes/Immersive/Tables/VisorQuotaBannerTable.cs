namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The places, sizes, levels and timing of the frame quota banners, frame px at 2560 x 1440 (origin top left, y down) on the
    /// flat page that <c>VisorGlassBend</c> bends onto the glass; seconds for times. Measured from the approved picture's own
    /// generator: a design point maps to frame x = (x - 100.1) / 0.9220 and y = (y - 12.5) / 0.9846, a cap height to cap / 0.9846
    /// (the text is laid square), a horizontal distance or letter gap to d / 0.9220 and a stroke width to w / 0.9528. Every banner
    /// is centred on the frame's centre column. The fired screen draws its heading as the urgent days banner's, its reason as the
    /// days caption and its stats rows as the bonus row (<see cref="VisorFiredTable"/> holds the rest). Constants only.
    /// </summary>
    internal static class VisorQuotaBannerTable
    {
        // ---------------------------------------------------------------------------------------------------- life

        /// <summary>Seconds a banner or the fired screen takes to fade in from nothing, and to fade out from full.</summary>
        internal const float FadeIn = 0.15f, FadeOut = 0.4f;

        /// <summary>A stock banner or fired screen counts as shown only while its alpha is above this.</summary>
        internal const float VisibleAlpha = 0.02f;

        // ---------------------------------------------------------------------------------------------------- the big words

        /// <summary>The big words' baseline (QUOTA REACHED, the days left), cap height and level.</summary>
        internal const float WordsY = 637.315f, WordsCap = 40.626f, WordsLevel = 1f;

        /// <summary>The extra advance after each letter of QUOTA REACHED, and of the days left.</summary>
        internal const float MetSpacing = 10.846f, DaysSpacing = 8.677f;

        /// <summary>The days left's centre right of the frame's centre while urgent, which leaves room for the triangle.</summary>
        internal const float UrgentShift = 26.03f;

        // ---------------------------------------------------------------------------------------------------- rules

        /// <summary>The flat rows of the rules above and below the big words.</summary>
        internal const float RuleTopY = 568.251f, RuleBottomY = 665.753f;

        /// <summary>How far each rule runs past either end of its text: the met words, the days left and the new quota.</summary>
        internal const float MetReach = 43.384f, DaysReach = 54.23f, QuotaReach = 75.922f;

        internal const float RuleWidth = 1.679f, RuleLevel = 0.6f;

        // ---------------------------------------------------------------------------------------------------- foot row

        /// <summary>The foot row's baseline: the overtime bonus row under the met words, the caption under the days left.</summary>
        internal const float FootY = 710.441f;

        /// <summary>A small caption's cap height and level (the bonus label, the days caption, the new quota's head).</summary>
        internal const float LabelCap = 12.696f, LabelLevel = 0.6f;

        /// <summary>The extra advance after each letter of a row's label (the bonus label, a fired stats label), and of the other captions.</summary>
        internal const float RowLabelSpacing = 4.338f, LabelSpacing = 5.423f;

        /// <summary>The bonus amount's cap height, extra advance and level.</summary>
        internal const float AmountCap = 21.328f, AmountSpacing = 2.169f, AmountLevel = 1f;

        /// <summary>The gap between a row's label and its value (the bonus amount, a fired stat); the pair is centred together.</summary>
        internal const float RowGap = 15.184f;

        // ---------------------------------------------------------------------------------------------------- new quota

        /// <summary>The head's baseline above the amount.</summary>
        internal const float HeadY = 556.063f;

        /// <summary>The counting amount's baseline, cap height and level (no extra advance).</summary>
        internal const float NumberY = 647.471f, NumberCap = 62.97f, NumberLevel = 1f;

        /// <summary>The flat row of the rule under the amount.</summary>
        internal const float QuotaRuleY = 673.878f;

        // ---------------------------------------------------------------------------------------------------- triangle

        /// <summary>
        /// The <c>warning-triangle</c> part's scale: the part is authored 21 design px tall (the notification line's mark) and the
        /// banner's is 34.
        /// </summary>
        internal const float TriangleScale = 34f / 21f;

        /// <summary>The triangle's middle left of the days left's first letter, and above the words' baseline.</summary>
        internal const float TriangleToText = 49.892f, TriangleAboveBaseline = 17.266f;

        /// <summary>
        /// The part's middle above its origin, part px: half its 21.328 px stroke height less the 2.5 px its origin stands above
        /// the base stroke.
        /// </summary>
        internal const float TriangleMiddle = 8.164f;

        /// <summary>
        /// The part's ink about its origin, part px: half its width, and its reach above and below the origin. The theme bundle's
        /// mesh bounds (x -26.40 to 26.40, y -15.59 to 31.78 up) less <see cref="TriangleHalo"/>.
        /// </summary>
        internal const float TriangleInkHalf = 14.4f, TriangleInkTop = 19.78f, TriangleInkBottom = 3.59f;

        /// <summary>The part's halo beyond its ink, part px.</summary>
        internal const float TriangleHalo = 12f;

        // ---------------------------------------------------------------------------------------------------- light

        /// <summary>The light's rectangle beyond the banner's ink: the strokes' and texts' halo.</summary>
        internal const float CoverMargin = 12f;
    }
}
