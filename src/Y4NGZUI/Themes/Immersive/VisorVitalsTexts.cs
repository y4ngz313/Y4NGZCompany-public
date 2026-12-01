using System.Globalization;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>How far the carried weight has climbed: its text's ink and whether the small warning triangle stands beside it.</summary>
    internal enum VisorWeightStep
    {
        Ink,
        Warning,
        WarningTriangle,
    }

    /// <summary>
    /// Where the three top-left texts the frame's vitals draw sit, in frame px, y down, and how they behave: the carried
    /// weight (right-aligned, upper case, its colour and small triangle by the pounds carried, a pulse when they change),
    /// the push-to-talk icon, and the CRITICAL INJURY caption with its triangle (a flicker that fades out). All three lean
    /// with the health track's own slope (<see cref="Lean"/>, no bend). Engine-free.
    /// </summary>
    internal static class VisorVitalsTexts
    {
        /// <summary>The slope dy/dx of the health track and of every line under it, as the vitals mesh draws them.</summary>
        internal const float Lean = 0.12454f;

        /// <summary>
        /// The health track's centre line's y at frame x <paramref name="x"/>: vitals.fbx's track moved by
        /// <see cref="VisorFrameLayout.TopLineShift"/> as the vitals draw it. The number, the texts and the icon hang from it.
        /// </summary>
        internal static float TrackY(float x) => TrackY(x, VisorFrameLayout.TopLineShift);

        /// <summary>The same line with vitals.fbx's track moved by <paramref name="topLineShift"/> instead.</summary>
        internal static float TrackY(float x, float topLineShift) => Lean * x + 49.8f + topLineShift;

        // The small warning triangle's extents about its origin on the text baseline (part px, y down).
        internal const float TriangleInkHalfWidth = 8.93f;
        internal const float TriangleHaloHalfWidth = 21.54f;
        internal const float TriangleHaloTop = -26.19f;

        // The dark edge's reach beyond a glyph's or an icon's ink (ImmersiveStyle.EdgePx, IconEdgePx).
        private const float EdgeReach = 2.2f;

        // The antialiased pixel past that edge the light's cover still holds.
        private const float EdgeFeather = 1f;

        // How far inside the atlas padding the weight's, the caption's and the chat's dark edge ends, frame px. TMP's edge ramp
        // reaches about 0.71 screen px outside the contour (the shader's rsqrt(dot(pixelSize, pixelSize))), 0.975 frame px at
        // 1920x1080; below 1080p the glyph quad's rim alpha comes back, passes the light's 0.001 clip and the overlay shows as a box.
        internal const float EdgeClearPx = 1.05f;

        // ------------------------------------------------------------------------------------------------------ weight

        /// <summary>The weight's right edge: the health track's right end.</summary>
        internal const float WeightRight = 544.36f;

        internal const float WeightCap = 14.22f;
        internal const float WeightGap = 0.54f;

        /// <summary>The small triangle's origin left of the weight text's layout left edge.</summary>
        internal const float WeightTriangleLead = 13.02f;

        /// <summary>From this many pounds the weight is in the warning colour.</summary>
        internal const int WarningFrom = 65;

        /// <summary>From this many pounds the small warning triangle stands beside the weight too.</summary>
        internal const int TriangleFrom = 100;

        internal const float WeightRest = 0.85f;
        internal const float WeightPeak = 1f;

        /// <summary>A pulse's length: its level falls from <see cref="WeightPeak"/> to <see cref="WeightRest"/> in this many seconds.</summary>
        internal const float WeightPulseSeconds = 0.4f;

        private static string _stockText;
        private static string _upperText = string.Empty;

        /// <summary>The weight's baseline at frame x <paramref name="x"/>: 34.554 under the track's line.</summary>
        internal static float WeightBaselineAt(float x) => TrackY(x) + 34.554f;

        /// <summary>The weight's colour step for <paramref name="pounds"/>, whichever unit its text shows.</summary>
        internal static VisorWeightStep Step(int pounds) =>
            pounds >= TriangleFrom ? VisorWeightStep.WarningTriangle : pounds >= WarningFrom ? VisorWeightStep.Warning : VisorWeightStep.Ink;

        /// <summary>
        /// The stock weight text upper-cased with the invariant culture; empty for none. The last text is kept, so the same
        /// text again returns the same string and allocates nothing.
        /// </summary>
        internal static string WeightText(string stock)
        {
            if (string.IsNullOrEmpty(stock))
                return string.Empty;
            if (string.Equals(stock, _stockText, System.StringComparison.Ordinal))
                return _upperText;

            _stockText = stock;
            _upperText = stock.ToUpper(CultureInfo.InvariantCulture);
            return _upperText;
        }

        /// <summary>
        /// The weight's level <paramref name="sinceChange"/> seconds after its pounds changed: <see cref="WeightPeak"/> at
        /// the change, easing down to <see cref="WeightRest"/> along (1 - t / <see cref="WeightPulseSeconds"/>)^2 (the light
        /// pulse's settle) and meeting it with no step, never rising; <see cref="WeightRest"/> before the change, from
        /// <see cref="WeightPulseSeconds"/> on, and at NaN.
        /// </summary>
        internal static float WeightLevel(float sinceChange)
        {
            if (!(sinceChange >= 0f) || sinceChange >= WeightPulseSeconds)
                return WeightRest;

            float rest = 1f - sinceChange / WeightPulseSeconds;
            return WeightRest + (WeightPeak - WeightRest) * rest * rest;
        }

        /// <summary>The weight triangle's origin x for a text <paramref name="textWidth"/> wide.</summary>
        internal static float WeightTriangleX(float textWidth) => WeightRight - textWidth - WeightTriangleLead;

        // ------------------------------------------------------------------------------------------------- push-to-talk

        /// <summary>The icon's sprite box: the sprite rect's longest side, which leaves the visible ink 22 design px tall.</summary>
        internal const float IconBox = 25.5f;

        /// <summary>The icon's centre: on the health track's line, 31.44 px right of the track's end.</summary>
        internal const float IconX = 575.8f;

        internal static float IconY => TrackY(IconX);

        internal const float IconLevel = 0.8f;

        // --------------------------------------------------------------------------------------------------- caption

        internal const string CaptionText = "CRITICAL INJURY";

        /// <summary>The caption's layout left edge.</summary>
        internal const float CaptionX = 169.09f;

        internal const float CaptionCap = 14.22f;

        /// <summary>1.5 design px at the frame's horizontal fit, the notification line's letter gap.</summary>
        internal const float CaptionGap = 1.5f / 0.9220f;

        /// <summary>The small triangle's origin left of <see cref="CaptionX"/>.</summary>
        internal const float CaptionTriangleLead = 14.10f;

        /// <summary>How long one trigger shows the caption, seconds.</summary>
        internal const float CaptionSeconds = 2f;

        /// <summary>The flicker runs at full strength this long, then fades linearly to nothing over the rest.</summary>
        internal const float CaptionFullSeconds = 1f;

        /// <summary>Each of the flicker's two levels lasts this long: 2.5 cycles a second.</summary>
        internal const float FlickerHalfSeconds = 0.2f;

        internal const float FlickerHigh = 1f;
        internal const float FlickerLow = 0.45f;

        /// <summary>The caption belongs to health below this: a reading of this or more ends a show.</summary>
        internal const int CriticalBelow = 20;

        /// <summary>The caption's baseline at frame x <paramref name="x"/>: 51.819 under the track's line.</summary>
        internal static float CaptionBaselineAt(float x) => TrackY(x) + 51.819f;

        /// <summary>The caption triangle's origin x.</summary>
        internal static float CaptionTriangleX => CaptionX - CaptionTriangleLead;

        /// <summary>The caption shows <paramref name="sinceTrigger"/> seconds after its trigger: from 0 up to <see cref="CaptionSeconds"/>.</summary>
        internal static bool CaptionShown(float sinceTrigger) => sinceTrigger >= 0f && sinceTrigger < CaptionSeconds;

        /// <summary>
        /// The caption's level <paramref name="sinceTrigger"/> seconds after its trigger: the square flicker
        /// (<see cref="FlickerHigh"/> first, then <see cref="FlickerLow"/>, each <see cref="FlickerHalfSeconds"/>) times an
        /// envelope of 1 for <see cref="CaptionFullSeconds"/> and then a linear fall to 0 at <see cref="CaptionSeconds"/>;
        /// 0 where it is not shown.
        /// </summary>
        internal static float CaptionLevel(float sinceTrigger)
        {
            if (!CaptionShown(sinceTrigger))
                return 0f;

            float flicker = ((int)(sinceTrigger / FlickerHalfSeconds) & 1) == 0 ? FlickerHigh : FlickerLow;
            float envelope = sinceTrigger < CaptionFullSeconds ? 1f : (CaptionSeconds - sinceTrigger) / (CaptionSeconds - CaptionFullSeconds);
            return flicker * envelope;
        }

        // --------------------------------------------------------------------------------------------------- light

        /// <summary>
        /// The rectangle every item may draw in, frame px: from the caption triangle's halo on the left to the icon's edge
        /// on the right, from that halo's top to the weight's baseline at its right edge, the glyph edge included. The widest
        /// weight text and the caption lie inside it.
        /// </summary>
        internal static float CoverLeft => CaptionTriangleX - TriangleHaloHalfWidth;

        internal static float CoverTop => CaptionBaselineAt(CaptionTriangleX) + TriangleHaloTop;

        internal static float CoverRight => IconX + IconBox / 2f + EdgeReach + EdgeFeather;

        internal static float CoverBottom => WeightBaselineAt(WeightRight) + EdgeReach;
    }

    /// <summary>
    /// The weight's pulse: <see cref="Start"/> begins one only on a change after the first reading while the pickup and
    /// scan feedback is on and the vitals draw the weight; <see cref="Advance"/> gives the level at a time on the clock the
    /// caller keeps and ends the pulse when it has settled.
    /// </summary>
    internal struct VisorWeightPulse
    {
        private float _start;

        internal bool Running { get; private set; }

        /// <summary>True when a pulse began at <paramref name="now"/>.</summary>
        internal bool Start(bool primed, bool feedbackOn, bool drawn, float now)
        {
            if (!primed || !feedbackOn || !drawn)
                return false;

            _start = now;
            Running = true;
            return true;
        }

        /// <summary>The level at <paramref name="now"/>: <see cref="VisorVitalsTexts.WeightRest"/> when none runs.</summary>
        internal float Advance(float now)
        {
            if (!Running)
                return VisorVitalsTexts.WeightRest;

            float since = now - _start;
            Running = since < VisorVitalsTexts.WeightPulseSeconds;
            return VisorVitalsTexts.WeightLevel(since);
        }
    }

    /// <summary>
    /// The CRITICAL INJURY caption's show: <see cref="Trigger"/> starts it (again from the start if it already shows),
    /// <see cref="Heal"/> hides it at once, and <see cref="Advance"/> gives its level at a time on the caller's clock and
    /// ends the show when its time is up.
    /// </summary>
    internal struct VisorCaptionRun
    {
        private float _start;

        internal bool Running { get; private set; }

        internal void Trigger(float now)
        {
            _start = now;
            Running = true;
        }

        internal void Heal() => Running = false;

        /// <summary>
        /// A health reading that changed: from <see cref="VisorVitalsTexts.CriticalBelow"/> up it ends the show at once, so a
        /// heal that never goes through vanilla's heal trigger (a command, a set-health effect) hides the caption too.
        /// </summary>
        internal void Health(int hp)
        {
            if (hp >= VisorVitalsTexts.CriticalBelow)
                Running = false;
        }

        /// <summary>The level at <paramref name="now"/>: 0 when none runs or its time is up.</summary>
        internal float Advance(float now)
        {
            if (!Running)
                return 0f;

            float since = now - _start;
            Running = VisorVitalsTexts.CaptionShown(since);
            return VisorVitalsTexts.CaptionLevel(since);
        }
    }
}
