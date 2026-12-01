using System;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>
    /// The frame's loading text, engine-free, in frame px (x right, y down): vanilla's first loading line and its status, two
    /// centred lines under the compass line, each in capitals and cut with <see cref="VisorNoticeRules.CutMark"/> to
    /// <see cref="VisorStartupTable.StatusMaxWidth"/> through the caller's measure. A text is cut only when it changes, so a
    /// status the presenter repeats every tick costs one compare. <see cref="Fit"/> turns the compass line into one lean and
    /// one bend per text, as the notice lines do for the chin line; <see cref="Level"/> is the fade.
    /// </summary>
    internal sealed class VisorLoadingTextModel
    {
        /// <summary>The baseline of the status, below the compass line.</summary>
        internal const float SecondBaseline = VisorStartupTable.FirstBaseline + VisorStartupTable.LinePitch;

        /// <summary>Vanilla's first line: heavy, the brighter of the two.</summary>
        internal static readonly VisorText LineStyle = new VisorText
        {
            Text = "Line",
            Cap = VisorStartupTable.FirstCap,
            Spacing = VisorStartupTable.FirstSpacing,
            Align = VisorAlign.Centre,
            Level = VisorStartupTable.FirstLevel,
            Colour = ImmersiveStyle.Frame,
        };

        /// <summary>The status: smaller, dimmer and plain.</summary>
        internal static readonly VisorText StatusStyle = new VisorText
        {
            Text = "Status",
            Cap = VisorStartupTable.SecondCap,
            Spacing = VisorStartupTable.SecondSpacing,
            Align = VisorAlign.Centre,
            Level = VisorStartupTable.SecondLevel,
            Colour = ImmersiveStyle.Frame,
        };

        private string _lineRaw;
        private string _statusRaw;
        private string _line = string.Empty;
        private string _status = string.Empty;

        /// <summary>The first line as drawn: capitals, cut to fit; empty with none.</summary>
        internal string Line => _line;

        /// <summary>The status as drawn: capitals, cut to fit; empty with none.</summary>
        internal string Status => _status;

        /// <summary><paramref name="text"/> in capitals; null reads empty.</summary>
        internal static string Capitals(string text) => text == null ? string.Empty : text.ToUpperInvariant();

        /// <summary>
        /// Takes <paramref name="raw"/> as the first line. False, and no call to <paramref name="measure"/>, when it is the
        /// string given last time.
        /// </summary>
        internal bool SetLine(string raw, VisorTextWidth measure) => Set(ref _lineRaw, ref _line, raw, LineStyle, measure);

        /// <summary>
        /// Takes <paramref name="raw"/> as the status. False, and no call to <paramref name="measure"/>, when it is the
        /// string given last time.
        /// </summary>
        internal bool SetStatus(string raw, VisorTextWidth measure) => Set(ref _statusRaw, ref _status, raw, StatusStyle, measure);

        /// <summary>Forgets what was drawn, so the next <see cref="SetLine"/> and <see cref="SetStatus"/> cut and report again.</summary>
        internal void Reset()
        {
            _lineRaw = _statusRaw = null;
            _line = _status = string.Empty;
        }

        /// <summary>
        /// The alpha <paramref name="sinceShow"/> seconds after the Show cue and <paramref name="sinceHide"/> seconds after
        /// the Hide cue: the fade in times the fade out times <paramref name="layerAlpha"/>, the presenter's 1 or 0. A negative
        /// <paramref name="sinceHide"/> is not hiding and a negative <paramref name="sinceShow"/> is not shown.
        /// </summary>
        internal static float Level(float sinceShow, float sinceHide, float layerAlpha) =>
            VisorFrameNoticeModel.WarningFadeInAlpha(sinceShow) * VisorFrameNoticeModel.WarningFadeOutAlpha(sinceHide) * layerAlpha;

        /// <summary>
        /// The one lean and bend that carry a text whose ink runs from <paramref name="left"/> to <paramref name="right"/> along
        /// the compass line <paramref name="below"/> px under it: the anchor is the middle of the ink on the line, and the
        /// quadratic <c>midY + slope * dx + bend * dx * dx</c> passes through the line at both ends of the ink. A zero width
        /// takes the compass line's slope there and no bend.
        /// </summary>
        internal static void Fit(float left, float right, float below, out float midX, out float midY, out float slope, out float bend)
        {
            midX = (left + right) / 2f;
            midY = VisorFrameLayout.CompassBaseY(midX) + below;
            float half = (right - left) / 2f;
            if (!(half > 0f))
            {
                slope = VisorFrameLayout.CompassSlope(midX);
                bend = 0f;
                return;
            }

            float lineLeft = VisorFrameLayout.CompassBaseY(left) + below;
            float lineRight = VisorFrameLayout.CompassBaseY(right) + below;
            slope = (lineRight - lineLeft) / (2f * half);
            bend = ((lineLeft + lineRight) / 2f - midY) / (half * half);
        }

        private static bool Set(ref string last, ref string drawn, string raw, in VisorText style, VisorTextWidth measure)
        {
            if (string.Equals(raw, last, StringComparison.Ordinal))
                return false;

            last = raw;
            drawn = VisorTopRightModel.Cut(Capitals(raw), VisorStartupTable.StatusMaxWidth, style, measure, VisorNoticeRules.CutMark);
            return true;
        }
    }
}
