using TMPro;
using UnityEngine;

namespace Y4NGZUI.Themes.Immersive
{
    /// <summary>Measures the frame font's advance, for the cards that cut a text to the glyphs that fit.</summary>
    internal static class VisorFontRuler
    {
        // The ruler's two runs of one glyph: the advance is their width difference over their count difference, so the
        // glyph's bearing and ink width cancel.
        private const string RulerShort = "HH";
        private const string RulerLong = "HHHHHHHHHHHH";

        /// <summary>
        /// The font's advance per px of cap, from a hidden ruler of <paramref name="cap"/> px and no spacing under
        /// <paramref name="parent"/>; <paramref name="fallback"/> when the measure is not positive. A
        /// <paramref name="topLine"/> ruler measures the face a top-line text draws in first (<see cref="VisorFrameLabel"/>).
        /// </summary>
        internal static float AdvancePerCap(Transform parent, TMP_FontAsset font, float cap, float fallback, bool topLine = false)
        {
            var ruler = new VisorFrameLabel(parent, "Ruler", font, cap, 0f, TextAlignmentOptions.BaselineLeft, ImmersiveStyle.Frame,
                topLine: topLine);
            ruler.Show(false);
            ruler.SetText(RulerShort);
            float shortWidth = ruler.Measure();
            ruler.SetText(RulerLong);
            float advance = (ruler.Measure() - shortWidth) / (RulerLong.Length - RulerShort.Length);
            return advance > 0f ? advance / cap : fallback;
        }
    }
}
